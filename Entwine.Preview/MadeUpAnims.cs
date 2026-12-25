using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Anims;

namespace Entwine.Preview;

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
}

/// <summary> Animations for two that nobody has: everyday poses that loop, as tiles and previews like those out of a mod. For the pictures and checks where there are no mods. </summary>
internal static partial class MadeUpAnims
{
    private delegate (FigurePose A, FigurePose B) Pair(float t);

    /// <summary> One of them: its name, the seconds one round takes, and the two at a moment. </summary>
    private sealed record Made(string Name, float Seconds, Pair At);

    /// <summary> All of them, each with the figures of its two. </summary>
    public static (AnimTile Tile, IReadOnlyList<PreviewClip> Clips)[] Tiles() => [.. All.Select(made => (Tile(made.Name), Clips(made)))];

    /// <summary> A tile by its name alone, as if a mod of that name had it. <paramref name="adult"/>: said to be no everyday one, for where the two kinds are held apart; the figures are everyday all the same. </summary>
    public static AnimTile Tile(string name, AnimPlace place = AnimPlace.Free, bool adult = false)
    {
        AnimPart Part(PartSide side) => new(name, "", new EmoteId { Place = place }, new Dictionary<int, string>(), side, 1f, "");
        var facts = new ClipFacts(null, name, 3f, 101, 0f, 0f, 0f);
        return new AnimTile(new FoundAnim
        {
            Id = name, Name = name, Title = name, Mod = name, ModName = name, Author = "", Sure = 1f, Why = "made up", Adult = adult, AdultWhy = "",
            Variants = [new AnimVariant("", [Part(PartSide.Gives), Part(PartSide.Takes)])],
        }, [facts, facts with { }], false);
    }

    /// <summary> The two as previews: 48 moments of one round, in the numbers a preview is kept in. </summary>
    private static PreviewClip[] Clips(Made made)
    {
        const int keys = PreviewClip.MostKeys;
        var numbers = new int[2][];
        var places = new Vector3[PreviewClip.Joints];
        for (var person = 0; person < 2; person++)
        {
            numbers[person] = new int[3 * keys * PreviewClip.Joints];
            for (var k = 0; k < keys; k++)
            {
                var (a, b) = made.At(made.Seconds * k / keys);
                Joints(person == 0 ? a : b, places);
                for (var i = 0; i < 3 * places.Length; i++)
                    numbers[person][3 * places.Length * k + i] = (int)MathF.Round(places[i / 3][i % 3] / 0.002f);
            }
        }

        return [.. numbers.Select(own => Clip(own, made.Seconds, keys))];
    }

    // A preview is only ever made from a clip or read from the disk, so the way in is by its own constructor.
    private static PreviewClip Clip(int[] numbers, float seconds, int keys)
    {
        var clip = (PreviewClip)typeof(PreviewClip).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, [typeof(int[])])!.Invoke([numbers]);
        foreach (var (name, value) in new (string, object)[] { (nameof(PreviewClip.Duration), seconds), (nameof(PreviewClip.Shown), seconds), (nameof(PreviewClip.Model), 101), (nameof(PreviewClip.Keys), keys) })
            typeof(PreviewClip).GetProperty(name)!.SetValue(clip, value);
        return clip;
    }

    private const float Thigh = 0.44f, Shin = 0.44f, Upper = 0.28f, Lower = 0.26f;

    private static float Wave(float t, float seconds, float shift = 0f) => MathF.Sin(MathF.Tau * (t / seconds + shift));

    private static Quaternion Turn(float yaw, float lean, float tilt)
        => Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * MathF.PI / 180f) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, lean * MathF.PI / 180f) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -tilt * MathF.PI / 180f);

    private static Vector3 V(float x, float y, float z) => new(x, y, z);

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

    private static readonly Made[] All =
    [
        new("Slow dance", 2.4f, t =>
        {
            var s = Wave(t, 2.4f);
            var a = Stand(V(0.07f * s, 0f, -0.17f), 0f);
            var b = Stand(V(0.07f * s, 0f, 0.17f), 180f);
            (a.Tilt, b.Tilt) = (7f * s, -7f * s);
            a.HandL = b.Hips + V(0.17f, 0.12f, 0.08f);
            a.HandR = b.Hips + V(-0.17f, 0.12f, 0.08f);
            b.HandL = a.Hips + V(-0.13f, 0.50f, -0.08f);
            b.HandR = a.Hips + V(0.13f, 0.50f, -0.08f);
            (a.FootL.Y, b.FootR.Y) = (0.06f + 0.04f * MathF.Max(s, 0f), 0.06f + 0.04f * MathF.Max(s, 0f));
            (a.FootR.Y, b.FootL.Y) = (0.06f + 0.04f * MathF.Max(-s, 0f), 0.06f + 0.04f * MathF.Max(-s, 0f));
            (a.Nod, b.Nod, b.Look) = (8f, 14f, 24f);
            return (a, b);
        }),
        new("Long hug", 3f, t =>
        {
            var s = Wave(t, 3f);
            var a = Stand(V(0f, 0f, -0.14f), 0f);
            var b = Stand(V(0f, 0f, 0.14f), 180f);
            (a.Lean, b.Lean, a.Tilt, b.Tilt) = (6f + s, 5f + s, 4f * s, -4f * s);
            a.HandL = b.Hips + V(0.05f, 0.34f, 0.14f);
            a.HandR = b.Hips + V(-0.08f, 0.24f, 0.14f);
            b.HandL = a.Hips + V(-0.06f, 0.44f, -0.14f);
            b.HandR = a.Hips + V(0.09f, 0.34f, -0.14f);
            (a.Look, b.Look, a.Nod, b.Nod) = (-22f, -22f, 14f, 14f);
            return (a, b);
        }),
        new("Lap pillow", 3.2f, t =>
        {
            var s = Wave(t, 3.2f);
            var a = Sit(V(-0.28f, 0f, 0f), 0f, 0.02f, 0.72f);
            a.Nod = 30f;
            a.HandL = V(-0.04f + 0.07f * s, 0.40f, 0.26f);
            a.HandR = V(-0.50f, 0.05f, -0.26f);
            a.KneeL = a.KneeR = Vector3.UnitY;
            var b = new FigurePose { Hips = V(0.56f, 0.10f, 0.30f), Yaw = 90f, Lean = -76f, Nod = 16f, HandL = V(0.40f, 0.26f, 0.20f), HandR = V(0.38f, 0.26f, 0.32f),
                FootL = V(1.08f, 0.06f, 0.18f), FootR = V(1.30f, 0.06f, 0.36f), KneeL = Vector3.UnitY, KneeR = Vector3.UnitY };
            return (a, b);
        }),
        new("Piggyback", 1.1f, t =>
        {
            var s = Wave(t, 1.1f);
            var a = Stand(V(0f, 0f, 0.02f), 60f);
            var q = Turn(60f, 0f, 0f);
            Vector3 O(float x, float y, float z) => Vector3.Transform(V(x, y, z), q);
            a.Hips.Y = 0.90f + 0.015f * MathF.Abs(s);
            a.Lean = 20f;
            a.FootL = O(0.09f, 0.06f + 0.10f * MathF.Max(s, 0f), 0.20f * s);
            a.FootR = O(-0.09f, 0.06f + 0.10f * MathF.Max(-s, 0f), -0.20f * s);
            var b = new FigurePose { Hips = a.Hips + O(0f, 0.12f, -0.21f), Yaw = 60f, Lean = 24f, Nod = -12f, Look = 14f };
            b.HandL = a.Hips + O(0.07f, 0.36f, 0.32f);
            b.HandR = a.Hips + O(-0.07f, 0.36f, 0.32f);
            b.FootL = a.Hips + O(0.23f, -0.22f, 0.26f);
            b.FootR = a.Hips + O(-0.23f, -0.22f, 0.26f);
            a.HandL = a.Hips + O(0.23f, 0.02f, 0.10f);
            a.HandR = a.Hips + O(-0.23f, 0.02f, 0.10f);
            return (a, b);
        }),
        new("Couch cuddle", 3.4f, t =>
        {
            var s = Wave(t, 3.4f);
            var a = Sit(V(-0.20f, 0f, 0f), 0f, 0.40f, 0.46f);
            var b = Sit(V(0.18f, 0f, 0f), 0f, 0.40f, 0.46f);
            (a.Lean, b.Lean, b.Tilt, a.Tilt) = (-10f, -6f + 3f * s, -15f + 3f * s, 3f);
            b.Nod = 14f;
            b.Look = 12f;
            a.HandL = V(0.36f, 0.86f, -0.02f);
            b.HandR = V(-0.12f, 0.74f + 0.01f * s, 0.17f);
            b.FootL = V(0.50f, 0.42f, 0.28f);
            b.FootR = V(0.30f, 0.42f, 0.36f);
            return (a, b);
        }),
        new("Princess carry", 2.6f, t =>
        {
            var s = Wave(t, 2.6f);
            var a = Stand(V(0f, 0f, 0f), 0f);
            a.Lean = -6f;
            var b = new FigurePose { Hips = V(0.06f, 1.02f + 0.01f * s, 0.32f), Yaw = 90f, Lean = -52f, Tilt = 6f, Nod = 24f };
            b.HandL = V(-0.02f, 1.42f, -0.06f);
            b.HandR = V(0.02f, 1.18f, 0.36f);
            b.FootL = V(0.66f, 0.86f + 0.08f * s, 0.30f);
            b.FootR = V(0.64f, 0.82f - 0.08f * s, 0.42f);
            b.KneeL = b.KneeR = Vector3.UnitY;
            a.HandR = V(-0.20f, 1.20f, 0.40f);
            a.HandL = V(0.36f, 1.04f, 0.40f);
            a.Nod = 14f;
            return (a, b);
        }),
        new("Hand in hand", 1.2f, t =>
        {
            var s = Wave(t, 1.2f);
            var a = Stand(V(-0.24f, 0f, 0f), 25f);
            var b = Stand(V(0.24f, 0f, 0f), 25f);
            foreach (var side in new[] { 1f, -1f })
            {
                var step = V(0.42f, 0f, 0.90f) * (0.22f * s * side);
                var up = 0.06f + 0.09f * MathF.Max(s * side, 0f);
                if (side > 0f)
                    (a.FootL, b.FootL) = (a.FootL + step with { Y = up - 0.06f }, b.FootL + step with { Y = up - 0.06f });
                else
                    (a.FootR, b.FootR) = (a.FootR + step with { Y = up - 0.06f }, b.FootR + step with { Y = up - 0.06f });
            }

            a.HandL = b.HandR = V(0.02f, 0.80f, 0.06f + 0.06f * s);
            (a.Look, b.Look) = (18f, -18f);
            return (a, b);
        }),
        new("Head pats", 0.9f, t =>
        {
            var s = Wave(t, 0.9f);
            var a = Stand(V(-0.30f, 0f, 0f), 90f);
            var b = Sit(V(0.22f, 0f, 0f), -90f, 0.02f, 0.30f);
            b.KneeL = V(0f, 1f, 0.6f);
            b.KneeR = V(0f, 1f, -0.6f);
            b.Nod = -8f + 5f * s;
            a.Lean = 24f;
            a.Nod = 18f;
            a.HandR = V(0.20f, 0.84f + 0.02f * s, 0.05f * s);
            return (a, b);
        }),
        new("Back to back", 3.6f, t =>
        {
            var s = Wave(t, 3.6f);
            var a = Sit(V(-0.13f, 0f, 0f), -90f, 0.02f, 0.46f);
            var b = Sit(V(0.13f, 0f, 0f), 90f, 0.02f, 0.70f);
            (a.Lean, b.Lean) = (-4f + 3f * s, -4f - 3f * s);
            (a.Nod, b.Nod) = (-10f, 12f);
            a.KneeL = a.KneeR = b.KneeL = b.KneeR = Vector3.UnitY;
            return (a, b);
        }),
        new("Waltz", 4f, t =>
        {
            var turn = 30f + t / 4f * 360f;
            var q = Turn(turn, 0f, 0f);
            Vector3 O(float x, float y, float z) => Vector3.Transform(V(x, y, z), q);
            var s = Wave(t, 4f / 3f);
            var a = Stand(O(0f, 0f, -0.20f), turn);
            var b = Stand(O(0f, 0f, 0.20f), turn + 180f);
            a.HandR = O(-0.13f, 1.14f, 0.30f);
            b.HandL = O(-0.16f, 1.34f, -0.20f);
            a.HandL = b.HandR = O(0.52f, 1.30f, 0f);
            a.FootL += O(0f, 0f, 0.12f * s);
            b.FootR += O(0f, 0f, 0.12f * s);
            (b.Lean, b.Nod, b.Look) = (-8f, -6f, -20f);
            return (a, b);
        }),
        new("Good morning", 3.8f, t =>
        {
            var s = Wave(t, 3.8f);
            var a = new FigurePose { Hips = V(0.10f, 0.11f, -0.16f), Yaw = 90f, Lean = -88f, Nod = 8f, HandL = V(-0.42f, 0.16f, 0.18f), HandR = V(-0.02f, 0.10f, -0.34f), FootL = V(0.94f, 0.07f, -0.08f), FootR = V(0.92f, 0.07f, -0.30f), KneeL = Vector3.UnitY, KneeR = Vector3.UnitY };
            var b = new FigurePose { Hips = V(0.14f, 0.14f + 0.006f * s, 0.20f), Yaw = 90f, Lean = -88f, Tilt = 18f, Nod = 12f, Look = 30f, HandR = V(-0.20f, 0.28f + 0.01f * s, -0.12f), HandL = V(0.10f, 0.10f, 0.42f), FootL = V(0.94f, 0.07f, 0.34f), FootR = V(0.80f, 0.20f, 0.02f), KneeR = V(0f, 1f, -0.4f), KneeL = Vector3.UnitY };
            return (a, b);
        }),
        new("Forehead kiss", 3f, t =>
        {
            var s = Wave(t, 3f);
            var a = Stand(V(0f, 0.04f, -0.17f), 0f);
            var b = Stand(V(0f, -0.03f, 0.15f), 180f);
            (a.Lean, a.Nod) = (5f + 1.5f * s, 16f);
            (b.Lean, b.Nod) = (3f, -4f);
            a.HandL = V(0.10f, 1.42f, 0.10f);
            a.HandR = V(-0.10f, 1.42f, 0.10f);
            b.HandL = a.Hips + V(-0.15f, 0.18f, 0.10f);
            b.HandR = a.Hips + V(0.15f, 0.18f, 0.10f);
            return (a, b);
        }),
    ];

    /// <summary> The joints of somebody who stands like this, as a preview has them. </summary>
    private static void Joints(in FigurePose pose, Span<Vector3> into)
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
