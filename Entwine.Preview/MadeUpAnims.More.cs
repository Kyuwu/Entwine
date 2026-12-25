using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Anims;

namespace Entwine.Preview;

/// <summary> More everyday ones, for a wall of many: with those there are, every way two people can be is there more than once. </summary>
internal static partial class MadeUpAnims
{
    /// <summary> The ones above and these, each made for the place it looks like. </summary>
    public static (AnimTile Tile, IReadOnlyList<PreviewClip> Clips)[] Many() =>
        [.. All.Select(made => (Tile(made.Name, made.Name == "Couch cuddle" ? AnimPlace.Chair : AnimPlace.Free), (IReadOnlyList<PreviewClip>)Clips(made))), .. More.Select(more => (Tile(more.Made.Name, more.Place), (IReadOnlyList<PreviewClip>)Clips(more.Made)))];

    /// <summary> The same movement, one round of it in so many times the seconds. </summary>
    public static IReadOnlyList<PreviewClip> Paced(IReadOnlyList<PreviewClip> clips, float times)
    {
        var numbers = typeof(PreviewClip).GetField("numbers", BindingFlags.NonPublic | BindingFlags.Instance)!;
        return [.. clips.Select(clip => Clip((int[])numbers.GetValue(clip)!, clip.Shown * times, clip.Keys))];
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

    private static readonly (AnimPlace Place, Made Made)[] More =
    [
        (AnimPlace.Free, new("Back hug", 3f, t =>
        {
            var s = Wave(t, 3f);
            var a = Stand(V(0f, 0f, -0.15f), 20f);
            var b = Stand(V(0.03f, 0f, 0.13f), 20f);
            (a.Lean, b.Lean, a.Tilt, b.Tilt) = (8f, -3f, 3f * s, 3f * s);
            a.HandL = b.Hips + V(-0.03f, 0.24f, 0.17f);
            a.HandR = b.Hips + V(0.10f, 0.17f, 0.16f);
            b.HandL = b.Hips + V(0.05f, 0.30f, 0.19f);
            b.HandR = b.Hips + V(0.02f, 0.20f, 0.20f);
            (a.Look, b.Look, a.Nod, b.Nod) = (-24f, 14f, 16f, -6f);
            return (a, b);
        })),
        (AnimPlace.Free, new("Shoulder ride", 1.8f, t =>
        {
            var s = Wave(t, 1.8f);
            var a = Stand(V(0f, 0f, 0f), 30f);
            var q = Turn(30f, 0f, 0f);
            Vector3 O(float x, float y, float z) => Vector3.Transform(V(x, y, z), q);
            a.FootL = O(0.10f, 0.06f + 0.05f * MathF.Max(s, 0f), 0.10f * s);
            a.FootR = O(-0.10f, 0.06f + 0.05f * MathF.Max(-s, 0f), -0.10f * s);
            var b = new FigurePose { Hips = a.Hips + O(0f, 0.64f, -0.10f), Yaw = 30f, Lean = 6f + 3f * s, Nod = 4f };
            b.FootL = a.Hips + O(0.13f, 0.12f, 0.24f);
            b.FootR = a.Hips + O(-0.13f, 0.12f, 0.24f);
            a.HandL = a.Hips + O(0.14f, 0.26f, 0.20f);
            a.HandR = a.Hips + O(-0.14f, 0.26f, 0.20f);
            b.HandL = b.Hips + O(0.52f, 0.66f + 0.05f * s, 0.10f);
            b.HandR = b.Hips + O(-0.52f, 0.62f - 0.05f * s, 0.10f);
            return (a, b);
        })),
        (AnimPlace.Free, new("Proposal", 3f, t =>
        {
            var s = Wave(t, 3f);
            var a = new FigurePose { Hips = V(-0.42f, 0.50f, 0f), Yaw = 90f, Lean = 4f, Nod = -22f, FootL = V(-0.02f, 0.06f, 0.10f), FootR = V(-0.86f, 0.06f, -0.10f), KneeL = V(0.4f, 1f, 0f), KneeR = V(0.6f, -1f, 0f) };
            a.HandL = V(0.06f, 0.96f + 0.01f * s, 0.06f);
            a.HandR = V(0.04f, 0.90f + 0.01f * s, -0.06f);
            var b = Stand(V(0.44f, 0f, 0f), -90f);
            (b.Nod, b.Lean) = (20f, 3f + 2f * s);
            b.HandR = V(0.16f, 1.00f, 0.05f);
            b.HandL = V(0.34f, 1.32f, -0.08f);
            return (a, b);
        })),
        (AnimPlace.Free, new("Dance dip", 3.4f, t =>
        {
            var s = Wave(t, 3.4f);
            var a = Stand(V(-0.10f, 0f, 0f), 90f, 0.16f);
            (a.Lean, a.Nod) = (22f + 3f * s, 16f);
            a.FootL = V(0.06f, 0.06f, 0.26f);
            a.FootR = V(-0.36f, 0.06f, -0.20f);
            var b = new FigurePose { Hips = V(0.22f, 0.84f - 0.02f * s, 0.04f), Yaw = -90f, Lean = -56f - 5f * s, Nod = -24f, FootL = V(-0.10f, 0.06f, -0.12f), FootR = V(-0.30f, 0.34f, 0.22f) };
            a.HandR = V(0.52f, 1.02f, -0.12f);
            a.HandL = V(0.62f, 1.18f, 0.40f);
            b.HandR = V(0.62f, 1.20f, 0.40f);
            b.HandL = V(0.06f, 1.42f, -0.14f);
            return (a, b);
        })),
        (AnimPlace.Free, new("High five", 0.8f, t =>
        {
            var s = MathF.Max(Wave(t, 0.8f), 0f);
            var a = Stand(V(-0.44f, 0f, 0f), 90f);
            var b = Stand(V(0.44f, 0f, 0f), -90f);
            (a.Lean, b.Lean) = (4f + 6f * s, 4f + 6f * s);
            a.HandR = V(-0.16f + 0.14f * s, 1.44f + 0.16f * s, -0.08f);
            b.HandL = V(0.16f - 0.14f * s, 1.44f + 0.16f * s, -0.08f);
            return (a, b);
        })),
        (AnimPlace.Ground, new("Hair braiding", 2.4f, t =>
        {
            var s = Wave(t, 2.4f);
            var a = Sit(V(0f, 0f, -0.24f), 0f, 0.10f, 0.50f);
            var b = Sit(V(0f, 0f, 0.16f), 0f, 0.02f, 0.36f);
            a.FootL = V(0.36f, 0.06f, 0.30f);
            a.FootR = V(-0.36f, 0.06f, 0.30f);
            a.KneeL = V(0.9f, 1f, 0.3f);
            a.KneeR = V(-0.9f, 1f, 0.3f);
            a.HandL = V(0.10f, 0.74f + 0.04f * s, 0.06f);
            a.HandR = V(-0.10f, 0.74f - 0.04f * s, 0.06f);
            b.KneeL = b.KneeR = Vector3.UnitY;
            b.HandL = V(0.10f, 0.42f, 0.52f);
            b.HandR = V(-0.10f, 0.42f, 0.52f);
            (a.Nod, b.Nod) = (22f, 6f);
            return (a, b);
        })),
        (AnimPlace.Ground, new("Clapping game", 0.8f, t =>
        {
            var s = Wave(t, 0.8f);
            var a = Sit(V(-0.42f, 0f, 0f), 90f, 0.02f, 0.20f);
            var b = Sit(V(0.42f, 0f, 0f), -90f, 0.02f, 0.20f);
            a.KneeL = V(0.3f, 0.5f, 1f);
            a.KneeR = V(0.3f, 0.5f, -1f);
            b.KneeL = V(-0.3f, 0.5f, -1f);
            b.KneeR = V(-0.3f, 0.5f, 1f);
            a.HandL = V(-0.06f - 0.10f * MathF.Max(-s, 0f), 0.62f + 0.14f * s, 0.10f);
            b.HandR = V(0.06f + 0.10f * MathF.Max(-s, 0f), 0.62f + 0.14f * s, 0.10f);
            a.HandR = V(-0.06f - 0.10f * MathF.Max(s, 0f), 0.62f - 0.14f * s, -0.10f);
            b.HandL = V(0.06f + 0.10f * MathF.Max(s, 0f), 0.62f - 0.14f * s, -0.10f);
            (a.Lean, b.Lean) = (5f + 4f * s, 5f - 4f * s);
            return (a, b);
        })),
        (AnimPlace.Ground, new("Campfire", 3.4f, t =>
        {
            var s = Wave(t, 3.4f);
            var a = Sit(V(-0.22f, 0f, 0f), 6f, 0.02f, 0.42f);
            var b = Sit(V(0.22f, 0f, 0.02f), -6f, 0.02f, 0.40f);
            a.KneeL = a.KneeR = b.KneeL = b.KneeR = Vector3.UnitY;
            a.HandL = V(0.32f, 0.56f, -0.10f);
            a.HandR = V(-0.26f, 0.44f, 0.40f);
            b.HandL = V(0.24f, 0.46f, 0.38f);
            b.HandR = V(0.14f, 0.46f, 0.40f);
            (a.Tilt, b.Tilt, b.Look, a.Look) = (4f + 2f * s, -14f + 2f * s, 10f, 20f);
            b.Nod = 12f;
            return (a, b);
        })),
        (AnimPlace.Chair, new("Swinging legs", 1.4f, t =>
        {
            var s = Wave(t, 1.4f);
            var a = Sit(V(-0.25f, 0f, 0f), 0f, 0.46f, 0.40f);
            var b = Sit(V(0.25f, 0f, 0f), 0f, 0.46f, 0.40f);
            a.FootL = V(-0.14f, 0.16f, 0.42f + 0.18f * s);
            a.FootR = V(-0.36f, 0.16f, 0.42f - 0.18f * s);
            b.FootL = V(0.36f, 0.16f, 0.42f + 0.18f * s);
            b.FootR = V(0.14f, 0.16f, 0.42f - 0.18f * s);
            a.HandR = V(-0.50f, 0.52f, -0.04f);
            a.HandL = b.HandR = V(0f, 0.55f, 0.10f);
            b.HandL = V(0.50f, 0.52f, -0.04f);
            (a.Look, b.Look, a.Tilt, b.Tilt) = (22f, -22f, 4f, -4f);
            return (a, b);
        })),
        (AnimPlace.Chair, new("Lap seat", 3.2f, t =>
        {
            var s = Wave(t, 3.2f);
            var a = Sit(V(0f, 0f, 0f), 0f, 0.44f, 0.46f);
            a.Lean = -6f;
            var b = new FigurePose { Hips = V(-0.02f, 0.70f, 0.20f), Yaw = 90f, Lean = -6f + 2f * s, Tilt = 10f, Nod = 12f, Look = 20f, FootL = V(0.62f, 0.30f + 0.03f * s, 0.24f), FootR = V(0.60f, 0.28f - 0.03f * s, 0.36f) };
            b.HandL = V(0.12f, 1.02f, -0.04f);
            b.HandR = V(0.16f, 0.84f, 0.30f);
            a.HandR = V(-0.20f, 0.86f, 0.24f);
            a.HandL = V(0.26f, 0.78f, 0.30f);
            (a.Nod, a.Look) = (6f, -14f);
            return (a, b);
        })),
        (AnimPlace.Chair, new("Tea for two", 3f, t =>
        {
            var s = Wave(t, 3f);
            var a = Sit(V(-0.50f, 0f, 0f), 60f, 0.42f, 0.44f);
            var b = Sit(V(0.50f, 0f, 0f), -60f, 0.42f, 0.44f);
            a.HandR = V(-0.26f, 0.96f + 0.06f * s, 0.10f);
            b.HandL = V(0.26f, 0.96f - 0.06f * s, 0.10f);
            (a.Nod, b.Nod) = (4f + 3f * s, 4f - 3f * s);
            return (a, b);
        })),
        (AnimPlace.Ground, new("Stargazing", 4f, t =>
        {
            var s = Wave(t, 4f);
            var a = new FigurePose { Hips = V(0.04f, 0.11f, -0.20f), Yaw = 90f, Lean = -88f, Nod = 6f, HandR = V(-0.30f, 0.62f + 0.02f * s, -0.36f + 0.06f * s), HandL = V(0.02f, 0.10f, 0.02f), FootL = V(0.88f, 0.07f, -0.10f), FootR = V(0.88f, 0.07f, -0.30f) };
            var b = new FigurePose { Hips = V(0.06f, 0.11f, 0.24f), Yaw = 90f, Lean = -88f, Nod = 6f, Look = 16f, HandR = V(0.04f, 0.10f, 0.06f), HandL = V(-0.52f, 0.14f, 0.46f), FootL = V(0.62f, 0.06f, 0.34f), FootR = V(0.92f, 0.07f, 0.18f), KneeL = V(0f, 1f, 0.2f) };
            return (a, b);
        })),
        (AnimPlace.Ground, new("Afternoon nap", 3.6f, t =>
        {
            var s = Wave(t, 3.6f);
            var a = new FigurePose { Hips = V(-0.04f, 0.13f, -0.30f), Yaw = 0f, Tilt = 86f, Nod = 12f, HandL = V(0.44f, 0.08f, 0.02f), HandR = V(0.26f, 0.16f + 0.01f * s, 0.06f), FootL = V(-0.70f, 0.07f, -0.22f), FootR = V(-0.66f, 0.12f, -0.36f), KneeL = Vector3.UnitZ, KneeR = Vector3.UnitZ };
            var b = new FigurePose { Hips = V(-0.02f, 0.13f, 0.32f), Yaw = 180f, Tilt = -86f, Nod = 14f, HandR = V(0.46f, 0.08f, 0.04f), HandL = V(0.22f, 0.22f - 0.01f * s, 0.00f), FootL = V(-0.62f, 0.12f, 0.36f), FootR = V(-0.70f, 0.07f, 0.24f), KneeL = -Vector3.UnitZ, KneeR = -Vector3.UnitZ };
            return (a, b);
        })),
        (AnimPlace.Ground, new("Cloud watching", 3.8f, t =>
        {
            var s = Wave(t, 3.8f);
            var a = new FigurePose { Hips = V(0.10f, 0.11f, -0.02f), Yaw = 90f, Lean = -88f, Nod = 10f, HandR = V(-0.44f, 0.12f, -0.34f), HandL = V(-0.14f, 0.28f + 0.01f * s, 0.16f), FootL = V(0.62f, 0.06f, 0.08f), FootR = V(0.66f, 0.06f, -0.16f), KneeL = Vector3.UnitY, KneeR = Vector3.UnitY };
            var b = new FigurePose { Hips = V(-0.10f, 0.11f + 0.004f * s, 0.78f), Yaw = 0f, Lean = -80f, Nod = 14f, HandL = V(0.20f, 0.20f, 0.62f), HandR = V(-0.10f, 0.26f, 0.56f), FootL = V(0.02f, 0.06f, 1.32f), FootR = V(-0.20f, 0.07f, 1.58f), KneeL = Vector3.UnitY };
            return (a, b);
        })),
        (AnimPlace.Chair, new("Legs up", 3.4f, t =>
        {
            var s = Wave(t, 3.4f);
            var a = Sit(V(-0.26f, 0f, 0f), 0f, 0.44f, 0.46f);
            var b = new FigurePose { Hips = V(0.36f, 0.54f, -0.02f), Yaw = -90f, Lean = -26f + 2f * s, Nod = 14f, FootL = V(-0.44f, 0.66f, 0.10f), FootR = V(-0.40f, 0.66f, 0.26f), KneeL = Vector3.UnitY, KneeR = Vector3.UnitY };
            b.HandL = V(0.62f, 0.56f, -0.24f);
            b.HandR = V(0.16f, 0.80f, 0.12f);
            a.HandL = V(-0.02f, 0.80f + 0.01f * s, 0.24f);
            a.HandR = V(-0.36f, 0.74f, 0.26f);
            (a.Look, a.Nod) = (26f, 4f);
            return (a, b);
        })),
        (AnimPlace.Chair, new("Two readers", 3.8f, t =>
        {
            var s = Wave(t, 3.8f);
            var a = Sit(V(-0.13f, 0f, 0f), -90f, 0.46f, 0.52f);
            var b = Sit(V(0.13f, 0f, 0f), 90f, 0.46f, 0.52f);
            (a.FootL, a.FootR) = (V(-0.66f, 0.52f, -0.10f), V(-0.60f, 0.52f, 0.10f));
            (b.FootL, b.FootR) = (V(0.62f, 0.52f, -0.10f), V(0.66f, 0.52f, 0.10f));
            a.KneeL = a.KneeR = b.KneeL = b.KneeR = Vector3.UnitY;
            (a.HandL, a.HandR) = (V(-0.42f, 0.98f, -0.08f), V(-0.42f, 0.98f, 0.08f));
            (b.HandL, b.HandR) = (V(0.42f, 0.98f, -0.08f), V(0.42f, 0.98f, 0.08f));
            (a.Nod, b.Nod, a.Lean, b.Lean) = (16f + 3f * s, 16f - 3f * s, -5f, -5f);
            return (a, b);
        })),
        (AnimPlace.Chair, new("Shoulder rub", 1.8f, t =>
        {
            var s = Wave(t, 1.8f);
            var a = Stand(V(0f, 0f, -0.34f), 0f);
            var b = Sit(V(0f, 0f, 0.06f), 0f, 0.44f, 0.44f);
            (a.Lean, a.Nod) = (12f + 2f * s, 20f);
            a.HandL = V(0.13f, 1.06f + 0.02f * s, 0.02f);
            a.HandR = V(-0.13f, 1.06f - 0.02f * s, 0.02f);
            (b.Nod, b.Lean) = (12f, -2f + 2f * s);
            return (a, b);
        })),
        (AnimPlace.Bed, new("Bedtime story", 3.6f, t =>
        {
            var s = Wave(t, 3.6f);
            var a = Sit(V(-0.52f, 0f, -0.26f), 90f, 0.02f, 0.86f);
            a.FootL = V(0.34f, 0.07f, -0.16f);
            a.FootR = V(0.34f, 0.07f, -0.36f);
            (a.Lean, a.Nod) = (-24f, 28f);
            a.HandL = V(-0.18f, 0.42f + 0.02f * s, -0.16f);
            a.HandR = V(-0.18f, 0.42f + 0.02f * s, -0.36f);
            var b = new FigurePose { Hips = V(-0.02f, 0.12f, 0.24f), Yaw = 90f, Lean = -78f, Tilt = 10f, Nod = 26f, HandR = V(-0.24f, 0.25f, 0.04f), HandL = V(-0.06f, 0.27f, 0.28f), FootL = V(0.84f, 0.08f, 0.32f), FootR = V(0.70f, 0.08f, 0.12f), KneeR = V(0f, 1f, -0.3f) };
            return (a, b);
        })),
        (AnimPlace.Bed, new("Sleeping in", 4f, t =>
        {
            var s = Wave(t, 4f);
            var a = OnSide(V(-0.04f, 0f, -0.30f), 0.10f);
            a.HandR = V(0.16f, 0.24f + 0.01f * s, 0.14f);
            var b = new FigurePose { Hips = V(-0.02f, 0.11f, 0.24f), Yaw = -90f, Lean = -88f, Nod = 6f, Look = 30f, HandR = V(-0.10f, 0.16f, 0.42f), HandL = V(0.10f, 0.20f, 0.30f), FootL = V(-0.90f, 0.07f, 0.34f), FootR = V(-0.90f, 0.07f, 0.16f) };
            return (a, b);
        })),
        (AnimPlace.Bed, new("Lazy morning", 3.8f, t =>
        {
            var s = Wave(t, 3.8f);
            var a = new FigurePose { Hips = V(0.10f, 0.11f, -0.16f), Yaw = 90f, Lean = -88f, Nod = 8f, HandL = V(-0.42f, 0.16f, 0.18f), HandR = V(-0.02f, 0.10f, -0.34f), FootL = V(0.94f, 0.07f, -0.08f), FootR = V(0.92f, 0.07f, -0.30f), KneeL = Vector3.UnitY, KneeR = Vector3.UnitY };
            var b = new FigurePose { Hips = V(0.14f, 0.14f + 0.006f * s, 0.20f), Yaw = 90f, Lean = -88f, Tilt = 18f, Nod = 12f, Look = 30f, HandR = V(-0.20f, 0.28f + 0.01f * s, -0.12f), HandL = V(0.10f, 0.10f, 0.42f), FootL = V(0.94f, 0.07f, 0.34f), FootR = V(0.80f, 0.20f, 0.02f), KneeR = V(0f, 1f, -0.4f), KneeL = Vector3.UnitY };
            return (a, b);
        })),
        (AnimPlace.Free, new("Helping hand", 2f, t =>
        {
            var s = 0.5f + 0.5f * Wave(t, 2f);
            var a = Stand(V(0f, 0f, -0.46f), 0f, 0.12f);
            (a.Lean, a.Nod) = (24f - 8f * s, 14f);
            a.FootR += V(0f, 0f, -0.22f);
            var b = Sit(V(0f, 0f, 0.42f), 180f, 0.02f + 0.05f * s, 0.36f);
            b.KneeL = b.KneeR = V(0f, 1f, -0.4f);
            (b.Lean, b.Nod) = (4f, -16f);
            a.HandR = V(-0.05f, 0.72f + 0.05f * s, 0.02f);
            b.HandL = V(-0.05f, 0.70f + 0.05f * s, 0.06f);
            b.HandR = V(0.26f, 0.06f, 0.62f);
            a.HandL = a.Hips + V(0.24f, -0.10f, 0.12f);
            return (a, b);
        })),
        (AnimPlace.Free, new("Jump for joy", 0.9f, t =>
        {
            var up = MathF.Max(Wave(t, 0.9f), 0f);
            var a = Stand(V(-0.42f, 0.26f * up, 0f), 40f, 0.13f);
            var b = Stand(V(0.42f, 0.26f * up, 0f), -40f, 0.13f);
            a.HandL = a.Hips + V(0.24f, 0.62f + 0.26f * up, 0.16f);
            a.HandR = a.Hips + V(-0.34f, 0.56f + 0.26f * up, 0.10f);
            b.HandR = b.Hips + V(-0.24f, 0.62f + 0.26f * up, 0.16f);
            b.HandL = b.Hips + V(0.34f, 0.56f + 0.26f * up, 0.10f);
            (a.FootL.Z, b.FootR.Z) = (a.FootL.Z - 0.14f * up, b.FootR.Z - 0.14f * up);
            (a.Nod, b.Nod) = (-14f, -14f);
            return (a, b);
        })),
        (AnimPlace.Free, new("Spin around", 1.8f, t =>
        {
            var turn = 60f + t / 1.8f * 360f;
            var q = Turn(turn, 0f, 0f);
            Vector3 O(float x, float y, float z) => Vector3.Transform(V(x, y, z), q);
            var a = Stand(O(0f, 0f, -0.36f), turn, 0.12f);
            var b = Stand(O(0f, 0f, 0.36f), turn + 180f, 0.12f);
            (a.Lean, b.Lean, a.Nod, b.Nod) = (-20f, -20f, 6f, -8f);
            (a.FootL, a.FootR, b.FootL, b.FootR) = (O(0.12f, 0.06f, -0.16f), O(-0.12f, 0.06f, -0.20f), O(-0.12f, 0.06f, 0.16f), O(0.12f, 0.06f, 0.20f));
            a.HandL = b.HandR = O(0.10f, 1.18f, 0f);
            a.HandR = b.HandL = O(-0.10f, 1.18f, 0f);
            return (a, b);
        })),
        (AnimPlace.Free, new("Tug of war", 0.7f, t =>
        {
            var s = Wave(t, 0.7f);
            var a = Stand(V(-0.66f + 0.06f * s, 0f, 0f), 90f);
            var b = Stand(V(0.66f + 0.06f * s, 0f, 0f), -90f);
            (a.Lean, b.Lean, a.Nod, b.Nod) = (-24f - 5f * s, -24f + 5f * s, 14f, 14f);
            (a.Hips.Y, b.Hips.Y) = (0.84f, 0.84f);
            (a.FootL, a.FootR) = (V(-0.36f, 0.06f, -0.10f), V(-0.66f, 0.06f, 0.12f));
            (b.FootL, b.FootR) = (V(0.36f, 0.06f, 0.10f), V(0.66f, 0.06f, -0.12f));
            (a.HandL, a.HandR) = (V(-0.30f + 0.08f * s, 0.98f, 0f), V(-0.42f + 0.08f * s, 0.98f, 0f));
            (b.HandL, b.HandR) = (V(0.42f + 0.08f * s, 0.98f, 0f), V(0.30f + 0.08f * s, 0.98f, 0f));
            return (a, b);
        })),
        (AnimPlace.Free, new("Conga line", 1.1f, t =>
        {
            var s = Wave(t, 1.1f);
            var (a, b) = (Stand(V(0f, 0f, -0.22f), 0f), Stand(V(0f, 0f, 0.22f), 0f));
            (a.Lean, b.Lean, a.Tilt, b.Tilt) = (5f, 3f, 8f * s, 8f * s);
            a.HandL = b.Hips + V(0.15f, 0.44f, -0.08f);
            a.HandR = b.Hips + V(-0.15f, 0.44f, -0.08f);
            b.HandL = b.Hips + V(0.40f, 0.34f + 0.16f * s, 0.24f);
            b.HandR = b.Hips + V(-0.40f, 0.34f - 0.16f * s, 0.24f);
            a.FootL += V(0f, 0.12f * MathF.Max(s, 0f), 0.10f * s);
            b.FootL += V(0f, 0.12f * MathF.Max(s, 0f), 0.10f * s);
            a.FootR += V(0f, 0.12f * MathF.Max(-s, 0f), -0.10f * s);
            b.FootR += V(0f, 0.12f * MathF.Max(-s, 0f), -0.10f * s);
            return (a, b);
        })),
        (AnimPlace.Free, new("Catch me", 0.8f, t =>
        {
            var s = Wave(t, 0.8f);
            var (a, b) = (Run(V(0f, 0f, -0.22f), s), Run(V(0.04f, 0f, 0.22f), -s));
            a.HandL = b.Hips + V(0.12f, 0.36f, -0.12f);
            b.Look = 40f;
            return (a, b);

            static FigurePose Run(Vector3 at, float s)
            {
                var p = Stand(at, 0f);
                (p.Hips.Y, p.Lean, p.Nod) = (0.90f, 14f, -10f);
                p.FootL = at + V(0.09f, 0.06f + 0.30f * MathF.Max(-s, 0f), 0.30f * s);
                p.FootR = at + V(-0.09f, 0.06f + 0.30f * MathF.Max(s, 0f), -0.30f * s);
                p.HandL = p.Hips + V(0.24f, 0.22f - 0.10f * s, 0.14f - 0.28f * s);
                p.HandR = p.Hips + V(-0.24f, 0.22f + 0.10f * s, 0.14f + 0.28f * s);
                return p;
            }
        })),
        (AnimPlace.Free, new("Learn to fly", 1.2f, t =>
        {
            var s = Wave(t, 1.2f);
            var (a, b) = (Stand(V(0f, 0f, -0.16f), 0f, 0.13f), Stand(V(0f, 0f, 0.12f), 0f, 0.07f));
            (a.Lean, b.Lean, a.Tilt, b.Tilt, b.Nod) = (4f, 8f, 9f * s, 9f * s, -14f);
            b.HandL = b.Hips + V(0.70f, 0.46f - 0.20f * s, 0.02f);
            b.HandR = b.Hips + V(-0.70f, 0.46f + 0.20f * s, 0.02f);
            a.HandL = b.Hips + V(0.13f, 0.10f, -0.02f);
            a.HandR = b.Hips + V(-0.13f, 0.10f, -0.02f);
            return (a, b);
        })),
        (AnimPlace.Free, new("Guess who", 2.6f, t =>
        {
            var s = Wave(t, 2.6f);
            var (a, b) = (Stand(V(0f, 0.05f, -0.19f), 0f), Stand(V(0f, -0.03f, 0.12f), 0f));
            (a.Lean, a.Nod, a.Look, b.Nod) = (4f, 6f, 10f + 6f * s, -6f + 3f * s);
            a.HandL = b.Hips + V(0.05f, 0.68f, 0.13f);
            a.HandR = b.Hips + V(-0.05f, 0.68f, 0.13f);
            b.HandL = b.Hips + V(0.11f, 0.56f, 0.12f);
            b.HandR = b.Hips + V(-0.24f, 0.10f, 0.14f);
            return (a, b);
        })),
        (AnimPlace.Free, new("Side by side", 2.8f, t =>
        {
            var s = Wave(t, 2.8f);
            var a = Stand(V(-0.19f, 0f, 0f), 8f);
            var b = Stand(V(0.19f, 0f, 0f), -8f);
            (a.Tilt, b.Tilt, a.Look, b.Look) = (4f + 2f * s, -7f + 2f * s, 12f, -10f);
            a.HandL = b.Hips + V(0.10f, 0.42f, -0.12f);
            b.HandR = a.Hips + V(-0.08f, 0.10f, -0.14f);
            b.HandL = b.Hips + V(0.16f, 0.04f, 0.16f);
            return (a, b);
        })),
        (AnimPlace.Ground, new("First star", 4f, t =>
        {
            var s = Wave(t, 4f);
            var a = Sit(V(-0.78f, 0f, -0.16f), 52f, 0.02f, 0.44f);
            (a.Lean, a.Nod) = (-18f, -14f + 2f * s);
            a.HandL = V(-1.02f, 0.05f, -0.52f);
            a.HandR = V(-1.18f, 0.05f, -0.22f);
            a.KneeL = a.KneeR = Vector3.UnitY;
            var b = OnBack(V(0.30f, 0f, 0.06f));
            b.HandR = V(-0.20f, 0.62f + 0.03f * s, 0.14f + 0.04f * s);
            b.HandL = V(-0.30f, 0.12f, -0.18f);
            return (a, b);
        })),
        (AnimPlace.Ground, new("Story time", 3.4f, t =>
        {
            var s = Wave(t, 3.4f);
            var a = Kneel(V(-0.72f, 0f, -0.12f), 74f);
            (a.Nod, a.Lean) = (18f, 6f);
            a.HandL = V(-0.42f, 0.46f + 0.01f * s, -0.14f);
            a.HandR = V(-0.46f, 0.46f + 0.01f * s, 0.10f);
            var b = OnBack(V(0.36f, 0f, 0.05f));
            (b.Lean, b.Nod) = (-78f, 20f);
            b.HandL = b.Hips + V(-0.20f, 0.18f, -0.06f);
            b.HandR = b.Hips + V(-0.16f, 0.16f, 0.06f);
            return (a, b);
        })),
        (AnimPlace.Ground, new("Wake up", 2.8f, t =>
        {
            var s = Wave(t, 2.8f);
            var a = Kneel(V(0.62f, 0f, -0.38f), -14f);
            (a.Nod, a.Lean) = (24f, 14f);
            var b = OnSide(V(-0.10f, 0f, 0.10f), 0.34f);
            a.HandR = V(0.46f + 0.07f * s, 0.34f, 0.06f);
            a.HandL = V(0.74f, 0.06f, 0.02f);
            return (a, b);
        })),
        (AnimPlace.Ground, new("Snow angel", 1.6f, t =>
        {
            var s = Wave(t, 1.6f);
            var b = OnBack(V(0.10f, 0f, 0.12f));
            (b.HandL, b.HandR) = (V(-0.40f - 0.26f * s, 0.08f, 0.70f), V(-0.40f - 0.26f * s, 0.08f, -0.46f));
            (b.FootL, b.FootR) = (V(0.90f, 0.07f, 0.34f + 0.16f * s), V(0.90f, 0.07f, -0.10f - 0.16f * s));
            (b.KneeL, b.KneeR) = (Vector3.UnitY, Vector3.UnitY);
            var a = Sit(V(-1.02f, 0f, -0.30f), 70f, 0.02f, 0.34f);
            (a.KneeL, a.KneeR, a.Nod) = (Vector3.UnitY, Vector3.UnitY, 10f + 4f * s);
            (a.HandL, a.HandR) = (V(-0.72f, 0.56f + 0.06f * s, -0.30f), V(-0.74f, 0.56f - 0.06f * s, -0.14f));
            return (a, b);
        })),
        (AnimPlace.Ground, new("Big spoon", 3.6f, t =>
        {
            var s = Wave(t, 3.6f);
            var a = OnSide(V(0.03f, 0f, -0.15f), 0.16f);
            var b = OnSide(V(-0.05f, 0f, 0.10f), 0.36f);
            a.HandR = V(0.22f, 0.30f + 0.01f * s, 0.28f);
            return (a, b);
        })),
        (AnimPlace.Ground, new("Tea on the rug", 3f, t =>
        {
            var s = Wave(t, 3f);
            var a = Sit(V(0f, 0f, -0.46f), 0f, 0.02f, 0.26f);
            var b = Sit(V(0f, 0f, 0.46f), 180f, 0.02f, 0.26f);
            (a.KneeL, a.KneeR, b.KneeL, b.KneeR) = (V(1f, 0.5f, 0.3f), V(-1f, 0.5f, 0.3f), V(-1f, 0.5f, -0.3f), V(1f, 0.5f, -0.3f));
            (a.Nod, b.Nod, a.Lean, b.Lean) = (6f + 4f * s, 6f - 4f * s, 6f, 6f);
            (a.HandL, b.HandR) = (V(0.08f, 0.44f, -0.04f), V(0.08f, 0.44f, 0.04f));
            (a.HandR, b.HandL) = (V(-0.10f, 0.44f, -0.04f), V(-0.10f, 0.44f, 0.04f));
            return (a, b);
        })),
        (AnimPlace.Ground, new("Shared blanket", 3.4f, t =>
        {
            var s = Wave(t, 3.4f);
            var a = Sit(V(0f, 0f, -0.18f), 0f, 0.02f, 0.50f);
            var b = Sit(V(0f, 0f, 0.12f), 0f, 0.02f, 0.46f);
            (a.FootL, a.FootR) = (V(0.34f, 0.06f, 0.34f), V(-0.34f, 0.06f, 0.34f));
            (a.KneeL, a.KneeR, b.KneeL, b.KneeR) = (V(0.3f, 1f, 0f), V(-0.3f, 1f, 0f), Vector3.UnitY, Vector3.UnitY);
            (a.Lean, b.Lean, a.Nod, b.Look, a.Look) = (-6f + s, -14f + s, 18f, 14f, -20f);
            (a.HandL, a.HandR) = (V(-0.02f, 0.34f, 0.30f), V(0.05f, 0.28f, 0.32f));
            (b.HandL, b.HandR) = (V(0.14f, 0.50f, 0.42f), V(-0.14f, 0.50f, 0.42f));
            return (a, b);
        })),
    ];
}
