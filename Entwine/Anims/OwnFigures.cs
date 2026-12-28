using System;
using System.Numerics;

namespace Entwine.Anims;

/// <summary> How one figure stands at one moment: its hips, the way its trunk goes, and where its hands and feet are, all in metres round the middle of the pair. </summary>
internal struct FigurePose
{
    public Vector3 Hips;
    /// <summary> Degrees: which way it faces (0 is +Z), how far it leans forward (90 is face down, -90 on its back) and to its left. </summary>
    public float Yaw, Lean, Tilt;
    /// <summary> Degrees the head goes on forward and to its left from the trunk. </summary>
    public float Nod, Look;
    public Vector3 HandL, HandR, FootL, FootR;
    /// <summary> Which way the elbows and knees point; zero for the usual way. </summary>
    public Vector3 ElbowL, ElbowR, KneeL, KneeR;
    /// <summary> What the hands say; nothing for the usual loose ones. </summary>
    public HandSign SignL, SignR;
    /// <summary> A hand that is placed from the hips and not from its shoulder: one at the groin, which is by the hips on a body of any build. </summary>
    public bool GroinL, GroinR;
}

/// <summary> A sign a hand makes in the air: which way its fingers go, which way its palm looks, and how far each finger is closed, from 0 for straight to 1 for a fist; a thumb also stands off, to -1. The middle one also crooks: its top bends down and its root stays nearly up. It is on nobody then. </summary>
internal readonly record struct HandSign(Vector3 Along, Vector3 Palm, float Thumb, float Index, float Middle, float Ring, float Little, float Crook = 0f)
{
    public bool Made => Along != Vector3.Zero;

    /// <summary> How far one of the four fingers is closed, from the index on. </summary>
    public float Finger(int finger) => finger switch { 0 => Index, 1 => Middle, 2 => Ring, _ => Little };

    public static HandSign Between(in HandSign a, in HandSign b, float share) => new(Vector3.Lerp(a.Along, b.Along, share), Vector3.Lerp(a.Palm, b.Palm, share), float.Lerp(a.Thumb, b.Thumb, share),
        float.Lerp(a.Index, b.Index, share), float.Lerp(a.Middle, b.Middle, share), float.Lerp(a.Ring, b.Ring, share), float.Lerp(a.Little, b.Little, share), float.Lerp(a.Crook, b.Crook, share));
}

/// <summary> Entwine's own animations: everyday poses that go round, as figures of a few points. <see cref="OwnRig"/> puts them on a real body. </summary>
internal static partial class OwnAnims
{
    public delegate (FigurePose A, FigurePose B) Pair(float t);

    public delegate FigurePose Single(float t);

    /// <summary> One for two: its name, the seconds one round takes, and the two at a moment. </summary>
    public sealed record Made(string Name, float Seconds, Pair At);

    public sealed record Alone(string Name, AnimFolder Folder, float Seconds, Single At, AnimPlace Place = AnimPlace.Free, bool Adult = false);

    public const float Thigh = 0.44f, Shin = 0.44f, Upper = 0.28f, Lower = 0.26f;

    internal static float Wave(float t, float seconds, float shift = 0f) => MathF.Sin(MathF.Tau * (t / seconds + shift));

    internal static Quaternion Turn(float yaw, float lean, float tilt)
        => Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * MathF.PI / 180f) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, lean * MathF.PI / 180f) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -tilt * MathF.PI / 180f);

    internal static Vector3 V(float x, float y, float z) => new(x, y, z);

    /// <summary> Somebody standing at a place, arms down: what the others start from. </summary>
    public static FigurePose Stand(Vector3 at, float yaw, float apart = 0.10f)
    {
        var q = Turn(yaw, 0f, 0f);
        return new FigurePose
        {
            Hips = at + V(0f, 0.955f, 0f), Yaw = yaw,
            HandL = at + Vector3.Transform(V(0.27f, 0.82f, 0.05f), q), HandR = at + Vector3.Transform(V(-0.27f, 0.82f, 0.05f), q),
            FootL = at + Vector3.Transform(V(apart, 0.06f, 0f), q), FootR = at + Vector3.Transform(V(-apart, 0.06f, 0f), q),
        };
    }

    /// <summary> Somebody sitting on the floor or a seat of this height, legs forward. </summary>
    public static FigurePose Sit(Vector3 at, float yaw, float height, float reach = 0.62f)
    {
        var q = Turn(yaw, 0f, 0f);
        return new FigurePose
        {
            Hips = at + V(0f, height + 0.09f, 0f), Yaw = yaw,
            HandL = at + Vector3.Transform(V(0.17f, height + 0.17f, 0.30f), q), HandR = at + Vector3.Transform(V(-0.17f, height + 0.17f, 0.30f), q),
            FootL = at + Vector3.Transform(V(0.11f, 0.06f, reach), q), FootR = at + Vector3.Transform(V(-0.11f, 0.06f, reach), q),
        };
    }

    /// <summary> Somebody lying on their side, head to +X, the front to +Z. </summary>
    private static FigurePose OnSide(Vector3 at, float bend) => new()
    {
        Hips = at + V(0f, 0.15f, 0f), Yaw = 0f, Tilt = 84f, Nod = 14f,
        HandL = at + V(0.42f, 0.08f, 0.26f), HandR = at + V(0.42f, 0.24f, 0.26f),
        FootL = at + V(-0.66f, 0.08f, bend), FootR = at + V(-0.58f, 0.20f, bend + 0.06f),
        KneeL = V(0f, 0f, 1f), KneeR = V(0f, 0.3f, 1f),
    };

    /// <summary> Somebody lying on their back, head to -X, one knee up. </summary>
    private static FigurePose OnBack(Vector3 at) => new()
    {
        Hips = at + V(0f, 0.10f, 0f), Yaw = 90f, Lean = -88f, Nod = 10f,
        HandL = at + V(-0.10f, 0.08f, -0.32f), HandR = at + V(-0.10f, 0.08f, 0.32f),
        FootL = at + V(0.46f, 0.06f, -0.12f), FootR = at + V(0.84f, 0.07f, 0.12f),
        KneeL = Vector3.UnitY, KneeR = Vector3.UnitY,
    };

    /// <summary> Somebody on their knees, sitting on their heels. </summary>
    private static FigurePose Kneel(Vector3 at, float yaw)
    {
        var q = Turn(yaw, 0f, 0f);
        var pose = Sit(at, yaw, 0.17f, -0.08f);
        (pose.KneeL, pose.KneeR) = (Vector3.Transform(V(0.2f, -0.2f, 1f), q), Vector3.Transform(V(-0.2f, -0.2f, 1f), q));
        return pose;
    }

    /// <summary> The joints of somebody who stands like this, as a preview has them. </summary>
    public static void Joints(in FigurePose pose, Span<Vector3> into)
    {
        var q = Turn(pose.Yaw, pose.Lean, pose.Tilt);
        var hips = pose.Hips;
        Vector3 On(float x, float y, float z) => hips + Vector3.Transform(V(x, y, z), q);
        into[(int)FigureJoint.Hips] = hips;
        into[(int)FigureJoint.Waist] = On(0f, 0.16f, 0.012f);
        into[(int)FigureJoint.Chest] = On(0f, 0.35f, 0f);
        var neck = into[(int)FigureJoint.Neck] = On(0f, 0.50f, 0f);
        var headTurn = q * Quaternion.CreateFromAxisAngle(Vector3.UnitY, pose.Look * MathF.PI / 180f) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pose.Nod * MathF.PI / 180f);
        var skull = into[(int)FigureJoint.Head] = neck + Vector3.Transform(V(0f, 0.09f, 0.012f), headTurn);
        into[(int)FigureJoint.Crown] = skull + Vector3.Transform(V(0f, 0.20f, 0.01f), headTurn);

        var forward = Vector3.Transform(Vector3.UnitZ, q);
        var left = Vector3.Transform(Vector3.UnitX, q);
        foreach (var side in new[] { 1f, -1f })
        {
            var arm = (int)(side > 0f ? FigureJoint.ShoulderL : FigureJoint.ShoulderR);
            var shoulder = into[arm] = On(0.165f * side, 0.455f, 0f);
            var hand = side > 0f ? pose.HandL : pose.HandR;
            var hint = side > 0f ? pose.ElbowL : pose.ElbowR;
            var elbow = into[arm + 1] = Bend(shoulder, ref hand, Upper, Lower, hint != Vector3.Zero ? hint : left * (side * 0.7f) - forward * 0.6f - Vector3.UnitY * 0.5f);
            into[arm + 2] = hand;
            into[arm + 3] = hand + Vector3.Normalize(hand - elbow) * 0.11f;

            var leg = (int)(side > 0f ? FigureJoint.HipL : FigureJoint.HipR);
            var hip = into[leg] = On(0.09f * side, -0.02f, 0f);
            var foot = side > 0f ? pose.FootL : pose.FootR;
            var knees = side > 0f ? pose.KneeL : pose.KneeR;
            var knee = into[leg + 1] = Bend(hip, ref foot, Thigh, Shin, knees != Vector3.Zero ? knees : forward + left * (side * 0.12f));
            into[leg + 2] = foot;
            var lies = MathF.Abs(pose.Lean) > 60f;
            var toe = lies ? Vector3.Normalize(Vector3.UnitY + (foot - knee) * 0.6f) : Vector3.Transform(Vector3.UnitZ, Turn(pose.Yaw, 0f, 0f));
            into[leg + 3] = foot + toe * 0.15f - Vector3.UnitY * (lies ? 0f : 0.03f);
        }
    }

    /// <summary> Where the joint between two bones goes, bent towards a side; an end out of reach comes nearer. </summary>
    private static Vector3 Bend(Vector3 from, ref Vector3 to, float first, float second, Vector3 towards)
    {
        var way = to - from;
        var far = MathF.Max(way.Length(), 1e-4f);
        var line = way / far;
        var most = (first + second) * 0.995f;
        if (far > most)
            (far, to) = (most, from + line * most);
        far = MathF.Max(far, MathF.Abs(first - second) + 0.02f);
        var along = (first * first - second * second + far * far) / (2f * far);
        var off = MathF.Sqrt(MathF.Max(first * first - along * along, 0f));
        var out1 = towards - line * Vector3.Dot(towards, line);
        out1 = out1.LengthSquared() > 1e-6f ? Vector3.Normalize(out1) : Vector3.Normalize(Vector3.Cross(line, Vector3.UnitX + Vector3.UnitY * 0.01f));
        return from + line * along + out1 * off;
    }
}
