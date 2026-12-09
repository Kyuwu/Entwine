using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// How a free plug bends when it meets a body: a body walks into it from the front, the side and behind, stands still
/// against it, brushes past it, comes nearer than the plug can bend clear of, walks half round it, and the plug's
/// owner walks into a body while swaying; the owner turns from side to side with a body in front, slowly and fast; two
/// bodies stand close either side of it; the owner sits with the knees together and crouches. At 30, 60 and 144 frames
/// a second, with the plug's own idle animation moving all the while. Measured in the owner's own space against the
/// animation: how often each joint's bend turns the other way, the most a joint turns in one frame, how much the shape
/// moves while the bodies stand still touching, whether the chain bends both ways at once (an S), how far it goes into
/// the bodies (and its own thighs), how far it bends as a whole, how far its way turns round the shaft while bent its
/// most, and how often it swings from next to nothing to a good deal. Then its switch: off, the plug is its animation;
/// switched while bent, it eases; it goes to pairs only where it is off. "freeshape [word] [fps=30,60,144] [brief]
/// [trace]" prints the table, "freeshape checks [all]" runs the checks alone.
/// </summary>
internal static partial class EnteringTests
{
    /// <summary> The plug's bones and its tip, base first, as the probe follows them. </summary>
    private static readonly string[] ShapeBones = ["iv_ochinko_a", .. ChainBones];

    /// <summary> One scene: where the two bodies are at a time, in seconds, and when they stand still touching. </summary>
    /// <param name="TooClose"> The body comes nearer than the plug can bend clear of. </param>
    private sealed record ShapeScene(string Name, float Seconds, Func<float, (Vector3 Owner, Vector3 Other, float OtherYaw)> At, float StillFrom, float StillTo, bool Idle = true, bool OwnerWalks = false, bool TooClose = false)
    {
        /// <summary> How the plug's owner is turned at a time, in degrees about the up axis. </summary>
        public Func<float, float>? OwnerYaw { get; init; }

        /// <summary> A second body beside the first, and how it is turned. </summary>
        public Func<float, (Vector3 At, float Yaw)>? Second { get; init; }

        /// <summary> The owner's own thighs at a time: sitting or crouching (see <see cref="ThighPose"/>). </summary>
        public Func<float, ThighPose>? Thighs { get; init; }

        /// <summary> How far down the animation has the plug point, in degrees. </summary>
        public float PlugDown { get; init; }

        /// <summary> What the scene is checked for (see <see cref="RunFreeShape"/>). </summary>
        public ShapeKind Kind { get; init; }
    }

    /// <summary>
    /// What a scene is checked for. Plain: a body meets the plug and stands, the plug folds and keeps out. Round: the body
    /// walks half round it while it is folded its most toward where the body goes, so it must turn round its shaft to
    /// get out. Turning: its owner turns from side to side, so the body comes at it from either side in turn, and stops.
    /// Rubbing: as turning, once a second. Gap: two bodies close either side. Thighs: its own thighs, sitting or crouching.
    /// </summary>
    private enum ShapeKind { Plain, TooClose, Round, Turning, Rubbing, Gap, Thighs }

    /// <summary> The owner's thighs: how far raised from hanging (0) to forward (1), how far apart the knees are (the bones, from the middle, in metres), and how much higher than the hips the knees end. </summary>
    private readonly record struct ThighPose(float Raise, float KneeX, float KneeRise);

    /// <summary> Sets the owner's thighs: from the hip, a thigh as long as it is, swung forward by the raise, the knee drawn toward the middle as it comes up. </summary>
    private static void PoseThighs(FakeCharacter body, ThighPose pose)
    {
        foreach (var (side, sign) in new[] { ("l", 1f), ("r", -1f) })
        {
            var top = body.Rest($"j_asi_a_{side}");
            var knee = body.Rest($"j_asi_b_{side}");
            var angle = (pose.Raise * 90f - 90f) * DeformMath.RadiansPerDegree;
            var forward = new Vector3(0f, MathF.Sin(angle), MathF.Cos(angle)) * 0.38f;
            forward.Y += pose.KneeRise * pose.Raise;
            var x = sign * (0.10f + (pose.KneeX - 0.10f) * pose.Raise);
            knee.Pos = new Vector3(x, top.Pos.Y + forward.Y, top.Pos.Z + forward.Z);
        }
    }

    /// <summary> What one scene at one frame rate showed. </summary>
    private sealed class ShapeResult
    {
        public string Name = string.Empty;
        public float Fps;
        public float TouchSeconds;
        public int Flips;
        public float FlipsPerSecond => TouchSeconds > 0f ? Flips / TouchSeconds : 0f;
        public float MostTurn;
        public string MostTurnWhere = string.Empty;
        public float StillMost, StillJitter, StillTip;
        public string StillJitterWhere = string.Empty;
        public bool AlwaysAnimated = true, EverTouching;

        /// <summary> How far in it was each frame, by the time into the scene. </summary>
        public readonly List<(float Time, float Inside)> Insides = new();

        /// <summary> How far in the plug would be while the bodies stand, as its animation has it, in metres. </summary>
        public float AnimatedInside;

        /// <summary> The most the plug's own animation turns its first piece in a frame while the bodies stand, in degrees. </summary>
        public float AnimationTurn;

        public float InsideBetween(float from, float to) => Insides.Where(i => i.Time >= from && i.Time < to).Select(i => i.Inside).DefaultIfEmpty(0f).Max();

        /// <summary> Since when, in seconds into the scene, the plug has been exactly as its animation has it, without a break. </summary>
        public float AnimatedSince = float.MaxValue;
        public long TouchTicks;
        public int TouchFrames;
        public float TouchMicroseconds => TouchFrames > 0 ? TouchTicks * 1e6f / System.Diagnostics.Stopwatch.Frequency / TouchFrames : 0f;
        public float SShare, SMost;
        public float Inside, InsideStill;
        public float BaseShare;
        public float MostBend;
        public bool Settled;
        public bool Touched;
        public float RestOff;

        /// <summary> The most the whole plug is bent from its animation (its last piece against the animation's), in degrees. </summary>
        public float MostWhole;

        /// <summary> How far round its shaft the way it bends turned, in degrees, summed over the frames it was bent more than 45 degrees, and over those it was bent within 5 of its most (91). </summary>
        public float Sweep, SweepAtMost;

        /// <summary> How many times the whole bend rose from under 5 degrees to over 20. </summary>
        public int Swings;

        /// <summary> How far into its own thighs it went at the most, as shown and as the animation has it, in metres. </summary>
        public float OwnInside, OwnAnimatedInside;
    }

    /// <summary> How far a body walks in and stands, from the plug's base to its skin: 7 cm, the plug's last 8 cm or so would be inside. </summary>
    private const float ShapeIn = 0.07f, ShapeOut = 0.6f;

    /// <summary> A walk in over 1.2 s, standing till the given time, out over 0.8 s, and free after. </summary>
    private static float InStandOut(float t, float until) => t < 4.5f ? InAndOut(t) : t < until ? ShapeIn : InAndOut(t - until + 4.5f);

    /// <summary> The thighs come up over 0.8 s from half a second in, stay, and go down again over 0.8 s from the given time. </summary>
    private static float RaiseLower(float t, float until) => DeformMath.SmoothStep(0f, 1f, (t - 0.5f) / 0.8f) * (1f - DeformMath.SmoothStep(0f, 1f, (t - until) / 0.8f));

    /// <summary> A walk in over 1.2 s, three seconds standing, out over 0.8 s, and two seconds free. </summary>
    private static float InAndOut(float t)
    {
        if (t < 0.3f)
            return ShapeOut;
        if (t < 1.5f)
            return ShapeOut + (ShapeIn - ShapeOut) * DeformMath.SmoothStep(0f, 1f, (t - 0.3f) / 1.2f);
        if (t < 4.5f)
            return ShapeIn;
        if (t < 5.3f)
            return ShapeIn + (ShapeOut - ShapeIn) * DeformMath.SmoothStep(0f, 1f, (t - 4.5f) / 0.8f);
        return ShapeOut;
    }

    private static List<ShapeScene> ShapeScenes() =>
    [
        // Its front to the plug, the belly at the plug's height.
        new("front", 7f, t => (Vector3.Zero, new Vector3(0f, -0.2f, 0.05f + InAndOut(t) + 0.11f), 180f), 2.0f, 4.5f),

        // Its front to the plug, the hips at the plug's height: the plug meets the bottom of the trunk and the thighs.
        new("front, low", 7f, t => (Vector3.Zero, new Vector3(0f, 0f, 0.05f + InAndOut(t) + 0.11f), 180f), 2.0f, 4.5f),

        // Its back to the plug, the bottom of its trunk at the plug's height.
        new("behind", 7f, t => (Vector3.Zero, new Vector3(0f, -0.05f, 0.05f + InAndOut(t) + 0.11f), 0f), 2.0f, 4.5f),

        // From the plug's left side, across its middle: the trunk ends 3 cm past the plug's line.
        new("side", 7f, t => (Vector3.Zero, new Vector3(0.08f + (InAndOut(t) - ShapeIn) * 0.9f, -0.2f, 0.17f), -90f), 2.0f, 4.5f),

        // Walks past in front at 1.2 m/s, its trunk 3 cm over the tip.
        new("brush past", 4.5f, t => (Vector3.Zero, new Vector3(0.9f - 1.2f * Math.Clamp(t - 0.5f, 0f, 1.5f), -0.2f, 0.2f + 0.11f - 0.03f), -90f), 0f, 0f),

        // The plug's owner walks up to a body that stands, swaying as it walks, stands, and walks back.
        new("owner walks", 7f, t => (new Vector3(0f, 0f, InAndOut(0f) - InAndOut(t)), new Vector3(0f, -0.2f, 0.05f + ShapeOut + 0.11f), 180f), 2.0f, 4.5f, OwnerWalks: true),

        // Its front to the plug, coming in slowly and closer: its skin 2 cm from the plug's base, nearer than the plug
        // can bend clear of. It stands, and goes.
        new("too close", 11f, t =>
        {
            var skin = t < 8f
                ? ShapeOut + (0.02f - ShapeOut) * DeformMath.SmoothStep(0f, 1f, Math.Clamp((t - 0.3f) / 4f, 0f, 1f))
                : 0.02f + (ShapeOut - 0.02f) * DeformMath.SmoothStep(0f, 1f, Math.Clamp(t - 8f, 0f, 1f));
            return (Vector3.Zero, new Vector3(0f, -0.2f, 0.05f + skin + 0.11f), 180f);
        }, 5.0f, 8f, TooClose: true) { Kind = ShapeKind.TooClose },

        // Pressed against it, the other body walks half round the plug's owner, from in front to its left side, and stands.
        new("round", 8f, t =>
        {
            var turn = DeformMath.SmoothStep(0f, 1f, Math.Clamp((t - 2f) / 3f, 0f, 1f)) * MathF.PI / 2f;
            var into = InAndOut(MathF.Min(t, 3f));
            var centre = new Vector3(0f, -0.2f, 0.05f) + new Vector3(MathF.Sin(turn), 0f, MathF.Cos(turn)) * (into + 0.11f);
            return (Vector3.Zero, centre, 180f + turn * 180f / MathF.PI);
        }, 5.5f, 8f) { Kind = ShapeKind.Round },

        // The front again with the plug's own animation still: the fold must come to rest.
        new("front, still", 7f, t => (Vector3.Zero, new Vector3(0f, -0.2f, 0.05f + InAndOut(t) + 0.11f), 180f), 2.0f, 4.5f, Idle: false),

        // A body stands in front, and the plug's owner turns on the spot from side to side, then stops: by 40 degrees
        // each way once in four seconds, by 25 twice as often, and by 40 once a second.
        Turning("owner turns", 40f, 0.25f, 1) with { Kind = ShapeKind.Turning },
        Turning("owner turns, 25", 25f, 0.5f, 2) with { Kind = ShapeKind.Turning },
        Turning("owner turns fast", 40f, 1f, 4) with { Kind = ShapeKind.Rubbing },

        // Two bodies side by side come up with a 4 cm gap between their trunks, the plug in it: its wag grazes them.
        new("gap", 11.5f, t => (Vector3.Zero, new Vector3(GapAt, -0.2f, 0.13f + InStandOut(t, 9f) - ShapeIn), 180f), 2.0f, 9f)
        {
            Second = t => (new Vector3(-GapAt, -0.2f, 0.13f + InStandOut(t, 9f) - ShapeIn), 180f),
            Kind = ShapeKind.Gap,
        },

        // The owner sits down, its knees together, the plug pointing down into its thighs, and stands up again.
        new("sit", 9f, t => (Vector3.Zero, new Vector3(0f, -0.2f, 2f), 180f), 2.5f, 6.5f)
        {
            Thighs = t => new ThighPose(RaiseLower(t, 6.5f), SitKneeX, SitKneeRise),
            PlugDown = SitDown,
            Kind = ShapeKind.Thighs,
        },

        // The owner crouches, its knees close, the plug between its thighs: its wag grazes them.
        new("crouch", 9f, t => (Vector3.Zero, new Vector3(0f, -0.2f, 2f), 180f), 2.5f, 6.5f)
        {
            Thighs = t => new ThighPose(RaiseLower(t, 6.5f), CrouchKneeX, CrouchKneeRise),
            PlugDown = CrouchDown,
            Kind = ShapeKind.Thighs,
        },
    ];

    /// <summary> Where the two bodies of the gap stand either side of the plug: their trunks' flanks 2 cm from its line. </summary>
    private const float GapAt = 0.02f + 0.11f;

    /// <summary>
    /// The owner's thighs and plug sitting: the knees touching (their bones 10.5 cm apart), 15 cm lower than the hips,
    /// the plug pointing 30 degrees down. Crouching: the knees' skin about 3 cm apart, as high as the hips, the plug
    /// straight on.
    /// </summary>
    private const float SitKneeX = 0.0525f, SitKneeRise = -0.15f, SitDown = 30f, CrouchKneeX = 0.06f, CrouchKneeRise = 0f, CrouchDown = 0f;

    /// <summary> The body walks in to stand 7 cm from the plug's base and stays; the owner turns from 1.5 s on, so many times, and stops facing it. </summary>
    private static ShapeScene Turning(string name, float degrees, float often, int times)
    {
        var until = 1.5f + times / often;
        return new ShapeScene(name, until + 5.5f, t => (Vector3.Zero, new Vector3(0f, -0.2f, 0.05f + InStandOut(t, until + 3f) + 0.11f), 180f), until + 0.5f, until + 3f)
        {
            OwnerYaw = t => t < 1.5f || t > until ? 0f : degrees * MathF.Sin(MathF.Tau * often * (t - 1.5f)),
        };
    }

    /// <summary> The plug's own idle animation: a slow wag to the sides and up and down about its base, and the whole body bobbing, more while it walks. </summary>
    private sealed class PlugIdle
    {
        private readonly List<(FakeBone Bone, Vector3 Pos, Quaternion Rot, bool Chain)> rest = new();
        private readonly Vector3 root;

        public PlugIdle(FakeCharacter body)
        {
            foreach (var bone in body.Partials[0].Bones.Where(b => b.Name != "n_root"))
                rest.Add((bone, bone.Pos, bone.Rot, bone.Name.StartsWith("iv_ochinko_", StringComparison.Ordinal)));
            root = body.Rest("iv_ochinko_a").Pos;
        }

        public void Set(float t, bool idle, float walking)
        {
            var wag = idle ? Quaternion.CreateFromAxisAngle(Vector3.UnitY, 4f * DeformMath.RadiansPerDegree * MathF.Sin(MathF.Tau * 0.4f * t))
                             * Quaternion.CreateFromAxisAngle(Vector3.UnitX, 3f * DeformMath.RadiansPerDegree * MathF.Sin(MathF.Tau * 0.27f * t + 1f)) : Quaternion.Identity;
            var bob = idle ? new Vector3(0f, 0.004f * MathF.Sin(MathF.Tau * 0.3f * t), 0f) : Vector3.Zero;
            bob += walking * new Vector3(0.01f * MathF.Sin(MathF.Tau * 1f * t), 0.015f * MathF.Sin(MathF.Tau * 2f * t), 0f);
            foreach (var (bone, pos, rot, chain) in rest)
            {
                bone.Pos = (chain ? root + Vector3.Transform(pos - root, wag) : pos) + bob;
                bone.Rot = chain ? Quaternion.Normalize(wag * rot) : rot;
            }
        }
    }

    /// <summary> The plug's pieces, base to tip, in its owner's model space: as shown, and as the animation has them. </summary>
    private static (Vector3[] Shown, Vector3[] Animated) Pieces(FakeCharacter body)
    {
        var n = ShapeBones.Length;
        var shownPoints = new Vector3[n + 1];
        var animatedPoints = new Vector3[n + 1];
        for (var i = 0; i < n; i++)
        {
            shownPoints[i] = body.Now(ShapeBones[i]).Pos;
            animatedPoints[i] = body.Rest(ShapeBones[i]).Pos;
        }

        var lastRest = body.Rest(ShapeBones[^1]);
        var restWay = lastRest.Pos - body.Rest(ShapeBones[^2]).Pos;
        animatedPoints[n] = lastRest.Pos + restWay;
        var turn = Quaternion.Normalize(body.Now(ShapeBones[^1]).Rot * Quaternion.Conjugate(lastRest.Rot));
        shownPoints[n] = shownPoints[n - 1] + Vector3.Transform(restWay, turn);

        var shown = new Vector3[n];
        var animated = new Vector3[n];
        for (var i = 0; i < n; i++)
        {
            shown[i] = shownPoints[i + 1] - shownPoints[i];
            animated[i] = animatedPoints[i + 1] - animatedPoints[i];
        }

        return (shown, animated);
    }

    /// <summary> As a turn about an axis, scaled by its angle in degrees: what turns the animation's piece to the shown one. </summary>
    private static Vector3 TurnVector(Vector3 from, Vector3 to)
    {
        var axis = Vector3.Cross(from, to);
        var angle = DeformMath.AngleDegrees(from, to);
        return axis.LengthSquared() > 1e-14f && angle > 1e-4f ? Vector3.Normalize(axis) * angle : Vector3.Zero;
    }

    /// <summary> Each joint's bend beyond the animation, base first: the base joint turns the first piece, every one after it a piece against the one before. </summary>
    private static Vector3[] JointBends(FakeCharacter body)
    {
        var (shown, animated) = Pieces(body);
        var turns = new Vector3[shown.Length];
        for (var i = 0; i < shown.Length; i++)
            turns[i] = TurnVector(animated[i], shown[i]);
        var joints = new Vector3[shown.Length];
        for (var i = 0; i < shown.Length; i++)
            joints[i] = i == 0 ? turns[0] : turns[i] - turns[i - 1];
        return joints;
    }

    /// <summary> The plug's points in the world as its animation has them, base to tip, as <see cref="Chain"/> has them as shown. </summary>
    private static Vector3[] AnimatedChain(FakeCharacter body)
    {
        var points = ShapeBones.Select(b => body.World(body.Rest(b).Pos)).ToList();
        points.Add(points[^1] + (points[^1] - points[^2]));
        return points.ToArray();
    }

    /// <summary> Every bone of the plug just where its animation has it, to the bit. </summary>
    private static bool Animated(FakeCharacter body)
    {
        foreach (var bone in ShapeBones)
        {
            var now = body.Now(bone);
            var rest = body.Rest(bone);
            if (now.Pos != rest.Pos || now.Rot != rest.Rot || now.Scale != rest.Scale)
                return false;
        }

        return true;
    }

    /// <summary> How far the plug's skin goes into the other body at the most, in metres: its trunk and thighs as the engine takes them. </summary>
    private static float IntoBody(FakeCharacter plugBody, FakeCharacter body, bool animated = false)
    {
        var sticks = new List<(Vector3 A, Vector3 B, float Ra, float Rb)>
        {
            (body.WorldNow("j_kosi"), body.WorldNow("j_sebo_c"), 0.11f, 0.11f),
            (body.WorldNow("j_asi_a_l"), body.WorldNow("j_asi_b_l"), 0.075f, 0.075f * 0.7f),
            (body.WorldNow("j_asi_a_r"), body.WorldNow("j_asi_b_r"), 0.075f, 0.075f * 0.7f),
        };

        var points = animated ? AnimatedChain(plugBody) : Chain(plugBody);
        var worst = 0f;
        for (var k = 0; k + 1 < points.Length; k++)
        {
            for (var s = 0; s <= 4; s++)
            {
                var p = Vector3.Lerp(points[k], points[k + 1], s / 4f);
                foreach (var (a, b, ra, rb) in sticks)
                {
                    var line = b - a;
                    var u = Math.Clamp(Vector3.Dot(p - a, line) / line.LengthSquared(), 0f, 1f);
                    worst = MathF.Max(worst, ra + (rb - ra) * u + 0.015f - Vector3.Distance(p, a + line * u));
                }
            }
        }

        return worst;
    }

    /// <summary> How far the plug's skin goes into its owner's own thighs at the most, in metres, past its first piece: the thighs as the engine takes them for their own plug, a little thinner. </summary>
    private static float IntoOwnThighs(FakeCharacter plugBody, bool animated = false)
    {
        var points = animated ? AnimatedChain(plugBody) : Chain(plugBody);
        var worst = 0f;
        foreach (var side in new[] { "l", "r" })
        {
            var a = plugBody.WorldNow($"j_asi_a_{side}");
            var b = plugBody.WorldNow($"j_asi_b_{side}");
            var (ra, rb) = (0.075f * 0.85f, 0.075f * 0.85f * 0.7f);
            for (var k = 1; k + 1 < points.Length; k++)
            {
                for (var s = 0; s <= 4; s++)
                {
                    var p = Vector3.Lerp(points[k], points[k + 1], s / 4f);
                    var line = b - a;
                    var u = Math.Clamp(Vector3.Dot(p - a, line) / line.LengthSquared(), 0f, 1f);
                    worst = MathF.Max(worst, ra + (rb - ra) * u + 0.015f - Vector3.Distance(p, a + line * u));
                }
            }
        }

        return worst;
    }

    /// <summary> Points the plug's animation down by the given degrees about its base. </summary>
    private static void PointDown(FakeCharacter plugBody, float degrees)
    {
        if (degrees == 0f)
            return;

        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, degrees * DeformMath.RadiansPerDegree);
        var root = plugBody.Rest("iv_ochinko_a").Pos;
        foreach (var name in ShapeBones)
        {
            var bone = plugBody.Rest(name);
            bone.Pos = root + Vector3.Transform(bone.Pos - root, turn);
            bone.Rot = Quaternion.Normalize(turn * bone.Rot);
        }

        plugBody.ResetPose();
    }

    /// <param name="setUp"> Changes the plug's owner before anything is played. </param>
    /// <param name="each"> Called before every frame with the time in the scene. </param>
    private static ShapeResult PlayShape(ShapeScene scene, float fps, Action<World, Member>? setUp = null, Action<float, Member>? each = null)
    {
        var dt = 1f / fps;
        var start = scene.At(0f);
        using var plugBody = PlugBody(start.Owner, scene.OwnerYaw?.Invoke(0f) ?? 0f);
        PointDown(plugBody, scene.PlugDown);
        using var body = Body(start.Other, start.OtherYaw);
        var secondAt = scene.Second?.Invoke(0f);
        using var second = secondAt is { } placed ? Body(placed.At, placed.Yaw) : null;
        var (world, a, _) = Scene(plugBody, body, setup => setup.Sockets = []);
        if (second != null)
            world.Add(second, "Cyra").Setup.Sockets = [];
        setUp?.Invoke(world, a);
        var idle = new PlugIdle(plugBody);
        var result = new ShapeResult { Name = scene.Name, Fps = fps };

        // Settle first, the other body far off.
        for (var k = 0; k < (int)(0.5f * fps); k++)
        {
            idle.Set(k * dt - 0.5f, scene.Idle, 0f);
            if (scene.Thighs != null)
                PoseThighs(plugBody, scene.Thighs(0f));
            world.Frame(dt);
        }

        var plug = a.Plugs.Count > 0 ? a.Plugs[0] : null;
        var frames = (int)MathF.Round(scene.Seconds * fps);
        var bends = new List<Vector3[]>(frames);
        var touching = new List<bool>(frames);
        var tips = new List<Vector3>(frames);
        var wayBefore = Vector3.Zero;
        for (var k = 1; k <= frames; k++)
        {
            var t = k * dt;
            var (owner, other, yaw) = scene.At(t);
            var walking = scene.OwnerWalks ? MathF.Min(1f, Vector3.Distance(owner, scene.At(t - dt).Owner) / dt / 0.4f) : 0f;
            plugBody.Place(owner, scene.OwnerYaw?.Invoke(t) ?? 0f, 1f);
            body.Place(other, yaw, 1f);
            if (second != null)
            {
                var (secondNow, secondYaw) = scene.Second!(t);
                second.Place(secondNow, secondYaw, 1f);
            }

            idle.Set(t, scene.Idle, walking);
            if (scene.Thighs != null)
                PoseThighs(plugBody, scene.Thighs(t));
            each?.Invoke(t, a);
            var clock = System.Diagnostics.Stopwatch.GetTimestamp();
            world.Frame(dt);
            clock = System.Diagnostics.Stopwatch.GetTimestamp() - clock;
            if (plug?.Touching == true)
                (result.TouchTicks, result.TouchFrames) = (result.TouchTicks + clock, result.TouchFrames + 1);
            bends.Add(JointBends(plugBody));
            touching.Add(plug?.Touching == true);
            var animated = Animated(plugBody);
            result.AlwaysAnimated &= animated;
            if (!animated)
                result.AnimatedSince = float.MaxValue;
            else if (result.AnimatedSince == float.MaxValue)
                result.AnimatedSince = t;
            if (plug?.Touching == true)
                result.EverTouching = true;
            tips.Add(plugBody.Now(ShapeBones[^1]).Pos - plugBody.Rest(ShapeBones[^1]).Pos);
            var inside = IntoBody(plugBody, body);
            if (second != null)
                inside = MathF.Max(inside, IntoBody(plugBody, second));
            result.Insides.Add((t, inside));
            if (t >= scene.StillFrom && t < scene.StillTo)
            {
                result.AnimatedInside = MathF.Max(result.AnimatedInside, IntoBody(plugBody, body, animated: true));
                if (second != null)
                    result.AnimatedInside = MathF.Max(result.AnimatedInside, IntoBody(plugBody, second, animated: true));
            }

            if (scene.Thighs != null)
            {
                result.OwnInside = MathF.Max(result.OwnInside, IntoOwnThighs(plugBody));
                result.OwnAnimatedInside = MathF.Max(result.OwnAnimatedInside, IntoOwnThighs(plugBody, animated: true));
            }
            var animatedWay = plugBody.Rest(ShapeBones[1]).Pos - plugBody.Rest(ShapeBones[0]).Pos;
            if (k > 1 && t >= scene.StillFrom + 0.5f && t < scene.StillTo)
                result.AnimationTurn = MathF.Max(result.AnimationTurn, DeformMath.AngleDegrees(animatedWay, wayBefore));
            wayBefore = animatedWay;
            if (ShapeTrace && plug != null)
                Console.WriteLine($"   {t:F3} s  bend {plug.Bend * 180f / MathF.PI,6:F2} deg  way {plug.BendNow.X / MathF.Max(plug.Bend, 1e-9f):F3} {plug.BendNow.Y / MathF.Max(plug.Bend, 1e-9f):F3} {plug.BendNow.Z / MathF.Max(plug.Bend, 1e-9f):F3}  aim {plug.BendAim.Length() * 180f / MathF.PI:F2} {(plug.BendPressed ? "pressed" : "free")} pace {plug.BendPace.Length() * 180f / MathF.PI:F1}  touching {plug.Touching}  in {inside * 1000f:F1} mm  other at {other.X:F3} {other.Z:F3}");
            result.Inside = MathF.Max(result.Inside, inside);
            if (t >= scene.StillFrom && t < scene.StillTo)
                result.InsideStill = MathF.Max(result.InsideStill, inside);
        }

        // The way it bends, taken over all the frames it touched: a joint counts as turning over when it goes from
        // clearly one side of that to clearly the other.
        var joints = bends[0].Length;
        var way = Vector3.Zero;
        for (var k = 0; k < frames; k++)
        {
            if (touching[k])
                way += bends[k].Aggregate(Vector3.Zero, (s, v) => s + v);
        }

        way = way.LengthSquared() > 1e-8f ? Vector3.Normalize(way) : Vector3.UnitX;
        const float Clear = 1f;
        var sides = new int[joints];
        var touchFrames = 0;
        var sFrames = 0;
        float baseSum = 0f, allSum = 0f;
        for (var k = 0; k < frames; k++)
        {
            var b = bends[k];
            var total = b.Aggregate(Vector3.Zero, (s, v) => s + v);
            result.MostBend = MathF.Max(result.MostBend, b.Max(v => v.Length()));
            if (touching[k])
            {
                result.Touched = true;
                touchFrames++;
                baseSum += b[0].Length() + b[1].Length();
                allSum += b.Sum(v => v.Length());
            }

            // An S: one joint bent clearly one way about the chain's own bend, another clearly the other.
            var bendWay = total.LengthSquared() > 1e-6f ? Vector3.Normalize(total) : way;
            var most = 0f;
            var least = 0f;
            foreach (var v in b)
            {
                var along = Vector3.Dot(v, bendWay);
                most = MathF.Max(most, along);
                least = MathF.Min(least, along);
            }

            if (most > 2f && least < -2f)
            {
                sFrames++;
                result.SMost = MathF.Max(result.SMost, MathF.Min(most, -least));
            }

            if (!touching[k] && b.All(v => v.Length() < Clear))
                continue;

            for (var j = 0; j < joints; j++)
            {
                var along = Vector3.Dot(b[j], way);
                var side = along > Clear ? 1 : along < -Clear ? -1 : 0;
                if (side != 0 && sides[j] != 0 && side != sides[j])
                    result.Flips++;
                if (side != 0)
                    sides[j] = side;
            }
        }

        // The whole bend: how far, how far its way turns round while it is large, and how often it rises from next
        // to nothing to a good deal.
        var low = true;
        for (var k = 0; k < frames; k++)
        {
            var whole = bends[k].Aggregate(Vector3.Zero, (s, v) => s + v);
            var size = whole.Length();
            result.MostWhole = MathF.Max(result.MostWhole, size);
            if (k > 0)
            {
                var before = bends[k - 1].Aggregate(Vector3.Zero, (s, v) => s + v);
                if (size > 45f && before.Length() > 45f)
                    result.Sweep += DeformMath.AngleDegrees(before, whole);
                if (size > 86f && before.Length() > 86f)
                    result.SweepAtMost += DeformMath.AngleDegrees(before, whole);
            }

            if (size < 5f)
                low = true;
            else if (size > 20f && low)
                (result.Swings, low) = (result.Swings + 1, false);
        }

        result.TouchSeconds = touchFrames * dt;
        result.SShare = frames > 0 ? sFrames / (float)frames : 0f;
        result.BaseShare = allSum > 1e-4f ? baseSum / allSum : 0f;

        for (var k = 1; k < frames; k++)
        {
            for (var j = 0; j < joints; j++)
            {
                var change = (bends[k][j] - bends[k - 1][j]).Length();
                if (change > result.MostTurn)
                    (result.MostTurn, result.MostTurnWhere) = (change, $"joint {j} at {k * dt:F2} s");
            }

            // Standing still touching, the first half second let go by: how much the shape moves.
            var t = (k + 1) * dt;
            if (t >= scene.StillFrom + 0.5f && t < scene.StillTo)
            {
                for (var j = 0; j < joints; j++)
                {
                    result.StillMost = MathF.Max(result.StillMost, (bends[k][j] - bends[k - 1][j]).Length());
                    var jitter = k >= 2 ? (bends[k][j] - 2f * bends[k - 1][j] + bends[k - 2][j]).Length() : 0f;
                    if (jitter > result.StillJitter)
                        (result.StillJitter, result.StillJitterWhere) = (jitter, $"joint {j} at {t:F3} s");
                }

                result.StillTip = MathF.Max(result.StillTip, (tips[k] - tips[k - 1]).Length());
            }
        }

        result.Settled = plugBody.PoseIsUntouched(out _);
        result.RestOff = bends[^1].Max(v => v.Length());
        return result;
    }

    /// <summary> The checks: every scene at 30, 60 and 144 frames a second, the switch, and the switch going to pairs. </summary>
    public static void RunFreeShape(T t)
    {
        foreach (var scene in ShapeScenes())
        {
            var results = FrameRates.Select(fps => PlayShape(scene, fps)).ToArray();
            string Each(Func<ShapeResult, string> say) => string.Join(", ", results.Select(r => say(r)));
            var name = $"free plug, {scene.Name}";
            var kind = scene.Kind;
            var sides = kind is ShapeKind.Turning or ShapeKind.Rubbing;
            var touched = kind is ShapeKind.Gap or ShapeKind.Thighs || results.All(r => r.Touched);

            // A body that comes at it from either side in turn bends it the other way each time: one way at a time is all
            // that is asked there.
            if (sides)
                t.Check($"{name}: it bends one way at a time, never an S ({Each(r => $"{r.SShare * 100f:F0} %")} of frames)", touched && results.All(r => r.SShare == 0f));
            else
                t.Check($"{name}: it bends one way and keeps to it: no joint turns over ({Each(r => r.Flips.ToString())} times at 30, 60, 144 fps), never an S ({Each(r => $"{r.SShare * 100f:F0} %")} of frames)",
                    touched && results.All(r => r.Flips == 0 && r.SShare == 0f));

            // A body walking into it at 0.7 m/s folds it in a quarter of a second; bent its most it may turn round its
            // shaft twice as fast to get out of the way.
            var fastest = kind is ShapeKind.Round or ShapeKind.TooClose or ShapeKind.Turning or ShapeKind.Rubbing ? 330f : 165f;
            t.Check($"{name}: no joint turns faster than {fastest:F0} degrees a second, so less in a frame the more frames there are ({Each(r => $"{r.MostTurn:F2}")} degrees a frame)",
                results.All(r => r.MostTurn * r.Fps <= fastest) && results[0].MostTurn > results[1].MostTurn && results[1].MostTurn > results[2].MostTurn);
            t.Check($"{name}: it bends mostly at its base ({Each(r => $"{r.BaseShare * 100f:F0} %")} of the bend in the first two joints)",
                results.All(r => r.BaseShare >= 0.6f));

            var standing = scene.StillTo > scene.StillFrom;
            var stands = standing ? $", {Each(r => $"{r.InsideStill * 1000f:F1}")} mm while it stands" : string.Empty;
            switch (kind)
            {
                case ShapeKind.TooClose:
                    // The base joint bends no further than the plug's joints may (50 degrees as it comes): the rest of the plug stays in.
                    t.Check($"{name}: it bends as far as its joints may and no further ({Each(r => $"{r.MostBend:F1}")} degrees at a joint at the most, 50 allowed), {Each(r => $"{r.InsideStill * 1000f:F1}")} mm in while the body stands, where the animation has it {results[0].AnimatedInside * 100f:F1} cm in",
                        results.All(r => r.MostBend is > 49f and < 50.5f && r.InsideStill < 0.25f * r.AnimatedInside));
                    break;
                case ShapeKind.Round:
                    t.Check($"{name}: turning round its shaft to get out it goes in a little ({Each(r => $"{r.Inside * 1000f:F1}")} mm at the most, 7 allowed{stands})",
                        results.All(r => r.Inside < 0.007f && r.InsideStill < 0.001f));
                    break;
                case ShapeKind.Turning:
                    t.Check($"{name}: it stays out of the body ({Each(r => $"{r.Inside * 1000f:F1}")} mm in at the most, 5 allowed{stands}) and turns round its shaft bent its most no more than 90 degrees in all ({Each(r => $"{r.SweepAtMost:F0}")})",
                        results.All(r => r.Inside < 0.005f && r.InsideStill < 0.001f && r.SweepAtMost <= 90f));
                    break;
                case ShapeKind.Rubbing:
                    t.Check($"{name}: rubbed from side to side once a second it stays mostly out ({Each(r => $"{r.Inside * 1000f:F1}")} mm in at the most, 25 allowed{stands})",
                        results.All(r => r.Inside < 0.025f && r.InsideStill < 0.001f));
                    break;
                case ShapeKind.Gap:
                    t.Check($"{name}: grazed by its wag it is nudged aside, no more ({Each(r => $"{r.MostWhole:F1}")} degrees at the most, never from under 5 to over 20: {Each(r => r.Swings.ToString())} times), and no further in than its animation ({Each(r => $"{r.InsideStill * 1000f:F1} against {r.AnimatedInside * 1000f:F1}")} mm)",
                        results.All(r => r.MostWhole < 5f && r.Swings == 0 && r.InsideStill <= r.AnimatedInside + 0.0005f));
                    break;
                case ShapeKind.Thighs:
                    t.Check($"{name}: against its own thighs it bends a little ({Each(r => $"{r.MostWhole:F1}")} degrees at the most, never from under 5 to over 20: {Each(r => r.Swings.ToString())} times) and is no further in them than its animation ({Each(r => $"{r.OwnInside * 1000f:F1} against {r.OwnAnimatedInside * 1000f:F1}")} mm)",
                        results.All(r => r.MostWhole < 10f && r.Swings == 0 && r.OwnInside <= r.OwnAnimatedInside));
                    break;
                default:
                    t.Check($"{name}: it stays out of the body ({Each(r => $"{r.Inside * 1000f:F1}")} mm in at the most{stands})",
                        results.All(r => r.Inside < 0.0035f && r.InsideStill < 0.001f));
                    break;
            }

            // Standing: as the owner stops turning too. A graze where nothing else moves but the wag may start it moving
            // a little more than the wag in a frame (it meets the skin within the frame), never more than half as much again.
            if (standing && scene.Idle)
            {
                var (still, buzz) = kind is ShapeKind.Gap or ShapeKind.Thighs ? (1.5f, 1.5f) : (1.1f, 0f);
                t.Check($"{name}: standing{(sides ? " after the turning" : string.Empty)}, no joint moves faster than {still:F1} times its own animation turns it ({Each(r => $"{r.StillMost:F3} against {r.AnimationTurn:F3}")} degrees a frame) and it does not buzz ({Each(r => $"{r.StillJitter:F3}")} degrees of change from one frame's change to the next, at most 0.15{(buzz > 0f ? $" or {buzz:F1} times the animation's turn" : string.Empty)})",
                    results.All(r => r.StillMost <= still * r.AnimationTurn && r.StillJitter <= MathF.Max(0.15f, buzz * r.AnimationTurn)));
            }
            else if (standing)
            {
                t.Check($"{name}: standing against it with its animation still, it is still ({Each(r => $"{r.StillMost:F4}")} degrees a frame)",
                    results.All(r => r.StillMost == 0f && r.StillTip == 0f));
            }

            t.Check($"{name}: free again, it is just as its animation has it", results.All(r => r.Settled));
        }

        FreeSwitch(t);
        FreeSwitchTravels(t);
    }

    /// <summary> The front scene, as it is played for the switch and for adult content. </summary>
    private static ShapeScene FrontScene => ShapeScenes()[0];

    private static void FreeSwitch(T t)
    {
        // Off from the start: the plug follows its animation exactly, into the body as that has it.
        var off = FrameRates.Select(fps => PlayShape(FrontScene, fps, (_, a) => a.Setup.Plugs![0].FreeBend = false)).ToArray();
        t.Check($"free plug, switch off: it is just as its animation has it every frame, into the body as that has it ({string.Join(", ", off.Select(r => $"{r.Inside * 100f:F1}"))} cm), and never says it touches",
            off.All(r => r.AlwaysAnimated && r.Inside > 0.05f && !r.EverTouching));

        // Switched off while it is bent against the body, and on again a second later.
        var switched = FrameRates.Select(fps => PlayShape(FrontScene, fps, null, (time, a) => a.Setup.Plugs![0].FreeBend = time is < 3f or >= 4f)).ToArray();
        var back = FrameRates.Select(fps =>
        {
            float? at = null;
            var result = PlayShape(FrontScene, fps, null, (time, a) =>
            {
                a.Setup.Plugs![0].FreeBend = time < 3f;
                if (time >= 3f && at == null && a.Plugs[0].Bend <= 0f && a.Plugs[0].LagTurn == Vector3.Zero)
                    at = time;
            });
            return (Result: result, Back: at ?? float.MaxValue);
        }).ToArray();
        t.Check($"free plug, switched off while bent: it eases back to its animation, all the way in {string.Join(", ", back.Select(b => $"{b.Back - 3f:F2}"))} s, no joint faster than 165 degrees a second ({string.Join(", ", back.Select(b => $"{b.Result.MostTurn:F2}"))} degrees a frame), and stays so",
            back.All(b => b.Back - 3f < 2f && b.Result.MostTurn * b.Result.Fps <= 165f && b.Result.AnimatedSince <= 5f));
        t.Check($"free plug, switched on again against the body: it bends out of it again, smoothly ({string.Join(", ", switched.Select(r => $"{r.MostTurn:F2}"))} degrees a frame, {string.Join(", ", switched.Select(r => r.Flips.ToString()))} turns over, {string.Join(", ", switched.Select(r => $"{r.SShare * 100f:F0} %"))} S), out of it half a second later ({string.Join(", ", switched.Select(r => $"{r.InsideBetween(4.5f, 4.6f) * 1000f:F1}"))} mm in)",
            switched.All(r => r.MostTurn * r.Fps <= 165f && r.Flips == 0 && r.SShare == 0f && r.Settled && r.InsideBetween(4.5f, 4.6f) < 0.001f));

        // Without adult content nothing of it happens, the switch on.
        var everyday = FrameRates.Select(fps => PlayShape(FrontScene, fps, (world, _) => world.Engine.AllowAdult = false)).ToArray();
        t.Check("free plug, adult content off: the plug is just as its animation has it every frame, switch on", everyday.All(r => r.AlwaysAnimated && !r.EverTouching));
    }

    /// <summary> A plug as Entwine 0.20 knew it, before the switch: it reads a newer code as it reads any, skipping what it does not know. </summary>
    private sealed class PlugOf020
    {
        public string Name { get; set; } = string.Empty;
        public string Bones { get; set; } = string.Empty;
        public float Softness { get; set; } = 0.25f;
    }

    private sealed class SetupOf020
    {
        public List<PlugOf020>? Plugs { get; set; }
        public List<SocketSetup>? Sockets { get; set; }
    }

    private static void FreeSwitchTravels(T t)
    {
        var mine = CharacterSetup.CreateDefault("Me");
        var plain = Encoding.UTF8.GetString(JsonOf(ShareCode.EncodeForPairs(mine)));
        var copied = Encoding.UTF8.GetString(JsonOf(ShareCode.Encode(mine)));
        t.Check("free plug, sharing: a new setup bends, and while it does the switch does not go out: the code is the one from before it",
            mine.Plugs![0].FreeBend && !plain.Contains("FreeBend", StringComparison.Ordinal) && !copied.Contains("FreeBend", StringComparison.Ordinal));

        mine.Plugs[0].FreeBend = false;
        var code = ShareCode.EncodeForPairs(mine);
        var ok = ShareCode.TryDecode(code, out var sent, out _);
        var okCopied = ShareCode.TryDecode(ShareCode.Encode(mine), out var copiedBack, out _);
        t.Check("free plug, sharing: switched off, a pair gets it off, and so does a code copied by hand",
            ok && okCopied && Encoding.UTF8.GetString(JsonOf(code)).Contains("\"FreeBend\":false", StringComparison.Ordinal)
            && sent.Plugs is [{ FreeBend: false }] && copiedBack.Plugs is [{ FreeBend: false }]);

        // A code from before the switch reads as on.
        var node = JsonNode.Parse(JsonOf(code))!.AsObject();
        foreach (var plug in node["Plugs"]!.AsArray())
            plug!.AsObject().Remove("FreeBend");
        var bytes = Encoding.UTF8.GetBytes(node.ToJsonString());
        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
            deflate.Write(bytes, 0, bytes.Length);
        ok = ShareCode.TryDecode("ENT1:" + Convert.ToBase64String(packed.ToArray()), out var before, out _);
        t.Check("free plug, sharing: a setup from before the switch bends", ok && before.Plugs is [{ FreeBend: true }]);

        // Entwine 0.20 reads the new code and skips the switch.
        SetupOf020? read = null;
        string? problem = null;
        try
        {
            read = JsonSerializer.Deserialize<SetupOf020>(JsonOf(code), new JsonSerializerOptions { IncludeFields = true });
        }
        catch (JsonException e)
        {
            problem = e.Message;
        }

        t.Check($"free plug, sharing: Entwine 0.20 skips the switch and reads the rest ({problem ?? "no complaint"})",
            read is { Plugs: [{ Bones.Length: > 0 }], Sockets.Count: 2 } && read.Plugs[0].Name == mine.Plugs[0].Name);

        // With adult content off no plug goes out, so neither does its switch.
        var everyday = Encoding.UTF8.GetString(JsonOf(ShareCode.EncodeForPairs(mine, adult: false)));
        t.Check("free plug, sharing: with adult content off nothing of it goes out", !everyday.Contains("FreeBend", StringComparison.Ordinal));

        // A pair's own choice counts on this screen: their plug, set not to bend, keeps to its animation here.
        var pair = PlayShape(FrontScene, 60f, (_, a) =>
        {
            ShareCode.TryDecode(code, out var theirs, out var unused);
            a.Kin = Kin.Pair;
            a.Setup = theirs;
        });
        var pairOn = PlayShape(FrontScene, 60f, (_, a) =>
        {
            ShareCode.TryDecode(ShareCode.EncodeForPairs(CharacterSetup.CreateDefault("Them")), out var theirs, out var unused);
            a.Kin = Kin.Pair;
            a.Setup = theirs;
        });
        t.Check($"free plug, sharing: a pair's plug set not to bend keeps to its animation on this screen ({pair.Inside * 100f:F1} cm in), one set to bend bends ({pairOn.InsideStill * 1000f:F1} mm in while the body stands)",
            pair.AlwaysAnimated && pairOn.EverTouching && pairOn.InsideStill < 0.001f);
    }

    internal static bool ShapeTrace, ShapeBrief;

    /// <summary> The table: one line a scene and frame rate. </summary>
    internal static void ProbeFreeShape(string? word, float[] rates)
    {
        Console.WriteLine("scene              fps  touch s  flips/s  turn deg/f  still deg/f (anim)  jitter  S %  in mm  in still (anim)  base %  joint deg  whole deg  sweep  swings  own in (anim) mm  settled");
        foreach (var scene in ShapeScenes())
        {
            if (word != null && !scene.Name.Contains(word, StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (var fps in rates)
            {
                var r = PlayShape(scene, fps);
                if (ShapeTrace)
                    Console.WriteLine($"   still jitter at {r.StillJitterWhere}, a touching frame {r.TouchMicroseconds:F1} microseconds");
                if (ShapeBrief)
                {
                    Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{r.Name,-17}|{r.Fps,4:F0}|flips {r.Flips,2}|turn {r.MostTurn,5:F2}|still {r.StillMost,5:F3}/{r.AnimationTurn,5:F3}|jit {r.StillJitter,5:F3}|in {r.Inside * 1000f,5:F1}|still in {r.InsideStill * 1000f,4:F1}/{r.AnimatedInside * 1000f,5:F1}|whole {r.MostWhole,5:F1}|sweep {r.Sweep,4:F0} ({r.SweepAtMost,4:F0})|swings {r.Swings}|own {r.OwnInside * 1000f,4:F1}/{r.OwnAnimatedInside * 1000f,4:F1}|{(r.Settled ? "settled" : "NOT settled")}"));
                    continue;
                }

                Console.WriteLine($"{r.Name,-18} {r.Fps,3:F0}  {r.TouchSeconds,7:F2}  {r.FlipsPerSecond,7:F1}  {r.MostTurn,10:F2}  {r.StillMost,11:F3} ({r.AnimationTurn,5:F3})  {r.StillJitter,6:F3}  {r.SShare * 100f,3:F0}  {r.Inside * 1000f,5:F1}  {r.InsideStill * 1000f,8:F1} ({r.AnimatedInside * 1000f,5:F1})  {r.BaseShare * 100f,6:F0}  {r.MostBend,9:F1}  {r.MostWhole,9:F1}  {r.Sweep,5:F0}  {r.Swings,6}  {r.OwnInside * 1000f,6:F1} ({r.OwnAnimatedInside * 1000f,5:F1})  {(r.Settled ? "yes" : $"no ({r.RestOff:F2} deg)")}");
            }
        }
    }
}
