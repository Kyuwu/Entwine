using System;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary> Legs that walk under a movement: whoever carries somebody takes the steps of the one who really walks. Only the legs: hips and all above them stay where the movement has them,
/// as the other one hangs on them. </summary>
internal sealed partial class AnimPose
{
    /// <summary> How long the legs take from the movement into the walk, and back into it once they stand, in seconds. </summary>
    private const float SetsOffIn = 0.2f, StandsIn = 0.3f;

    /// <summary> How long the way the hips go is evened out over for the feet, in seconds: those go straight on, however the hips sway or push.
    /// The second is for the way from one movement into another. </summary>
    private const float Sways = 0.5f, Goes = 0.06f;

    /// <summary> How far the legs turn at the hips toward the way they go, in radians, where the body faces aside: nobody walks far with one leg across the other. </summary>
    private const float Twists = 40f * DeformMath.RadiansPerDegree;

    /// <summary> Walking back nobody kicks up their heels: from about this high, in metres, and this far tipped, in radians, a foot goes only half as much further. </summary>
    private const float BackHigh = 0.25f, BackTips = 0.9f;

    /// <summary> How much further the toes point down at the most to stay on the floor where the leg is too short for the step, in radians. Where that is not enough the step is shorter,
    /// down to this share of it. </summary>
    private const float Points = 0.5f, Shortest = 0.4f;

    /// <summary> How much further each foot is out to its side for legs that stay all across the way, in metres: they go past each other. </summary>
    private const float Wider = 0.1f;

    /// <summary> From here on a leg stretches ever less toward a foot that is too far, as a share of its length: all of it is only reached far beyond. </summary>
    private const float Stretches = 0.98f;

    /// <summary> Each leg on the body at rest, from its thigh to its toes; and whether both are whole. </summary>
    private readonly Xform[][] legAtRest = [new Xform[5], new Xform[5]];
    private bool legs;

    /// <summary> How far the legs are on their way into the walk, 0 to 1. </summary>
    private float strides;

    /// <summary> Where the spot of whoever walks is under this body, so that the feet are under its own hips; and which way this one faces, as long as it is sure. </summary>
    private Vector3 under, ahead;

    /// <summary> It faces back against whoever walks, and how much of the way there it has gone: then each leg takes the step of the other one, which is on its side. </summary>
    private bool faceBack;
    private float backward;

    /// <summary> To which side it is turned off the way, 1 for the left: kept while it goes over from one to the other, or the legs would snap round. And how far the ground is off its own. </summary>
    private float turnsTo = 1f, floor;

    /// <summary> It carries somebody, or its legs still go back from walking. </summary>
    public bool Carries => motion is { Carries: true } || strides > 0f;

    /// <summary> How much its legs walk, 0 to 1. </summary>
    public float Walks { get; private set; }

    private void BindLegs()
    {
        legs = here[Hips] && here[Seat];
        for (var side = 0; side < 2; side++)
        {
            var at = Under(rest[Hips], rest[Seat]);
            for (var k = 0; k < Legs[side].Length; k++)
            {
                legs &= here[Legs[side][k]];
                at = Under(at, rest[Legs[side][k]]);
                legAtRest[side][k] = at;
            }
        }
    }

    /// <summary> Has the legs of the pose to be shown walk. <paramref name="share"/>: how much the body is in the movement; <paramref name="comes"/>: it is still on the way from another.
    /// <paramref name="dt"/>: how long ago the last time was. </summary>
    private void Walk(Strides? steps, float share, bool comes, float dt, float large)
    {
        Walks = 0f;
        large = MathF.Abs(large);
        if (steps == null || !legs || !(large > 0.01f))
        {
            strides = 0f;
            return;
        }

        // On the way out of the movement they go on as they do.
        var (goes, begins) = (steps.Walks && (motion?.Carries ?? strides > 0f), strides <= 0f || dt > Away);
        strides = dt > Away ? goes ? 1f : 0f : Math.Clamp(strides + (goes ? dt / SetsOffIn : -dt / StandsIn), 0f, 1f);
        Walks = share * (1f - Left(strides));
        if (Walks <= 0f)
            return;

        var hips = Under(put[Hips], put[Seat]);
        var (left, right) = (Joint(0), Joint(1));
        var side = left - right;
        var front = new Vector3(-side.Z, 0f, side.X);
        front = front.LengthSquared() > 1e-8f ? Vector3.Normalize(front) : Vector3.Zero;
        var spot = 0.5f * (left + right) - steps.Middle / large;
        spot.Y = 0f;
        var evens = 1f - MathF.Exp(-dt / (comes ? Goes : Sways));
        (under, ahead) = begins ? (spot, front) : (under + (spot - under) * evens, ahead + (front - ahead) * evens);
        floor = begins ? steps.Floor : floor + (steps.Floor - floor) * evens;

        // All of it against the way the walker's hips face, which to the side is not the front of the body.
        var walker = Quaternion.CreateFromAxisAngle(Vector3.UnitY, steps.Faces);
        var seen = Vector3.Transform(ahead, Quaternion.Conjugate(walker));
        faceBack = seen.Z < (begins ? 0f : faceBack ? 0.3f : -0.3f);
        backward = begins ? faceBack ? 1f : 0f : Math.Clamp(backward + (faceBack ? dt : -dt) / StandsIn, 0f, 1f);

        // The legs turn toward the walker's, or right away from them.
        var (faces, back) = (MathF.Atan2(seen.X, seen.Z), 1f - Left(backward));
        if (backward is 0f or 1f)
            turnsTo = MathF.CopySign(1f, faces);
        faces = turnsTo * MathF.PI / 2f + MathF.IEEERemainder(faces - turnsTo * MathF.PI / 2f, MathF.Tau);
        var (on, away) = (Math.Clamp(faces, -Twists, Twists), Math.Clamp(faces - turnsTo * MathF.PI, -Twists, Twists));
        var legsFace = faces - (on + (away - on) * back);
        var yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, steps.Faces + legsFace);
        var wider = Vector3.Transform(Vector3.UnitX, walker) * (Wider * MathF.Abs(MathF.Sin(legsFace)) * (1f - 2f * back));
        Leg(0, steps, hips, left, walker, yaw, back, wider, large);
        Leg(1, steps, hips, right, walker, yaw, back, -wider, large);

        Vector3 Joint(int which) => hips.Pos + Vector3.Transform(Own(Legs[which][0]), hips.Rot);
    }

    /// <summary> Where a bone is against the one it hangs on, as this body is made. </summary>
    private Vector3 Own(int bone) => rest[bone].Pos + own[bone];

    private void Leg(int side, Strides steps, in Xform hips, Vector3 joint, Quaternion walker, Quaternion yaw, float back, Vector3 aside, float large)
    {
        var (leg, atRest) = (Legs[side], legAtRest[side]);
        ref readonly var step = ref steps.Of(side);
        ref readonly var other = ref steps.Of(1 - side);

        // Seen in a mirror what points out to the left points out to the right.
        var front = Quaternion.Conjugate(walker);
        var at = Vector3.Lerp(step.At, other.At, back) + aside;
        at.Y *= 1f - back * MathF.Max(at.Y, 0f) / (MathF.Max(at.Y, 0f) + BackHigh);
        var toesOut = Quaternion.Slerp(front * step.ToesOut, Quaternion.Conjugate(front * other.ToesOut), back);
        var kneeOut = Quaternion.Slerp(front * step.KneeOut, Quaternion.Conjugate(front * other.KneeOut), back);
        var tips = Quaternion.Slerp(step.Tips, other.Tips, back);
        var tipped = 2f * MathF.Acos(Math.Clamp(MathF.Abs(tips.W), 0f, 1f));
        tips = Quaternion.Slerp(tips, Quaternion.Identity, back * tipped / (tipped + BackTips));

        var ankle = under + at / large + new Vector3(0f, atRest[3].Pos.Y, 0f);
        if (back > 0f)
        {
            // Tipped otherwise than the walker's, neither heel nor ball of the foot goes into the floor.
            var (heel, ball) = (-Vector3.Transform(Vector3.UnitY, tips).Y * atRest[3].Pos.Y, Vector3.Transform(atRest[4].Pos - atRest[3].Pos, tips * yaw * toesOut).Y - atRest[4].Pos.Y);
            ankle.Y += back * MathF.Max(-ankle.Y - MathF.Min(heel, ball), 0f);
        }

        ankle.Y += floor / large;
        var (thigh, knee, shin) = (Own(leg[1]), Own(leg[2]), Own(leg[3]));
        var whole = thigh.Length() + knee.Length() + shin.Length();
        var line = ankle - joint;
        var far = line.Length() / MathF.Max(whole, 1e-4f);
        if (far > Stretches)
        {
            // What the foot is then too high, the toes make up for, and from there on a shorter step.
            var (down, foot) = (ankle.Y, MathF.Max(Own(leg[4]).Length(), 0.01f));
            var reach = whole * (1f - (1f - Stretches) * MathF.Exp((Stretches - far) / (1f - Stretches)));
            ankle = joint + line * (reach / line.Length());
            var most = foot * MathF.Sin(Points);
            if (ankle.Y - down > most)
            {
                var (drop, over) = (joint.Y - down - most, (ankle - joint) with { Y = 0f });
                over *= Math.Clamp(MathF.Sqrt(MathF.Max(reach * reach - drop * drop, 0f)) / MathF.Max(over.Length(), 1e-4f), Shortest, 1f);
                ankle = joint + over - new Vector3(0f, MathF.Sqrt(MathF.Max(reach * reach - over.LengthSquared(), 0f)), 0f);
            }

            var points = MathF.Asin(Math.Clamp((ankle.Y - down) / foot, 0f, MathF.Sin(Points)));
            tips = Quaternion.CreateFromAxisAngle(Vector3.Transform(Vector3.UnitX, yaw), points) * tips;
        }

        // By the knee's hinge and not by where its cap points: that would be along the leg for a heel kicked up as high as the hips.
        var cap = Vector3.Cross(ankle - joint, Vector3.Transform(Vector3.UnitX, yaw * kneeOut));
        if (!LegSolve.Pose(joint, ankle, cap, thigh.Length(), knee.Length(), shin.Length(), out var thighWay, out var kneeWay, out var shinWay, out var hinge))
            return;

        var (thighWas, above) = (put[leg[0]].Rot, hips.Rot);
        Put(0, Piece(0, thigh, thighWay));
        Put(1, Piece(1, knee, kneeWay));
        Put(2, Piece(2, shin, shinWay));
        Put(3, Quaternion.Normalize(tips * yaw * toesOut * atRest[3].Rot));
        Put(4, Quaternion.Normalize(above * rest[leg[4]].Rot * Quaternion.Slerp(step.Toes, Quaternion.Identity, back)));
        Drape(leg[0], thighWas);

        // How a piece of the leg is turned that runs this way, with the knee's hinge across.
        Quaternion Piece(int k, Vector3 next, Vector3 way)
        {
            var along = Vector3.Normalize(Vector3.Transform(next, atRest[k].Rot));
            return Quaternion.Normalize(LegSolve.FrameTurn(along, Vector3.Cross(Vector3.UnitZ, along), way, hinge) * atRest[k].Rot);
        }

        void Put(int k, Quaternion turn)
        {
            ref var bone = ref put[leg[k]];
            bone.Rot = Quaternion.Normalize(Quaternion.Slerp(bone.Rot, Quaternion.Normalize(Quaternion.Conjugate(above) * turn), Walks));
            bone.Pos = Vector3.Lerp(bone.Pos, Own(leg[k]), Walks);
            above = turn;
        }
    }

    /// <summary> The skirt goes along with a thigh that is somewhere else now. </summary>
    private void Drape(int moved, Quaternion was)
    {
        foreach (var (panel, thigh, side) in Panels)
        {
            if (thigh != moved || !here[panel[0]])
                continue;
            var by = Hangs.OnThigh(Turned(put[thigh].Rot), side) * Quaternion.Conjugate(Hangs.OnThigh(Turned(was), side));
            put[panel[0]].Rot = Quaternion.Normalize(Quaternion.Conjugate(seatAtRest) * by * seatAtRest * put[panel[0]].Rot);
        }

        Quaternion Turned(Quaternion local) => Quaternion.Normalize(seatAtRest * local * Quaternion.Conjugate(rest[moved].Rot) * Quaternion.Conjugate(seatAtRest));
    }
}
