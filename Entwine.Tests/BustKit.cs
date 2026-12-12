using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Made-up breasts for the checks: the cap of a ball for the older checks, and uneven ones whose outer skin is known
/// exactly, to tell how deep a hand or an arm goes into them. The truth here is never what the engine measured.
/// </summary>
internal static class BustKit
{
    /// <summary>
    /// A breast: the cap of a ball with its top at <paramref name="top"/>, facing <paramref name="facing"/>, standing
    /// <paramref name="rise"/> out of the body, and the body round it flat out to 13 cm from the top.
    /// </summary>
    internal static void Breast(ModelMaker maker, Vector3 top, Vector3 facing, float radius, float rise, (string Bone, int Weight)[] carried, (string Bone, int Weight)[] body, bool flatAround = true)
    {
        var (one, two) = SurfaceMeasure.Across(facing);
        var centre = top - facing * radius;
        var most = MathF.Acos(1f - rise / radius);
        for (var ring = 0; ring * 0.0025f <= most * radius; ring++)
        {
            var angle = ring * 0.0025f / radius;
            var count = ring == 0 ? 1 : 60;
            for (var k = 0; k < count; k++)
            {
                var turn = k * MathF.Tau / count;
                var way = one * MathF.Cos(turn) + two * MathF.Sin(turn);
                maker.Add(centre + radius * (facing * MathF.Cos(angle) + way * MathF.Sin(angle)), carried);
            }
        }

        if (!flatAround)
            return;

        for (var beside = radius * MathF.Sin(most) + 0.004f; beside <= 0.13f; beside += 0.004f)
        {
            for (var k = 0; k < 60; k++)
            {
                var turn = k * MathF.Tau / 60f;
                maker.Add(top - facing * rise + (one * MathF.Cos(turn) + two * MathF.Sin(turn)) * beside, body);
            }
        }
    }

    /// <summary>
    /// An uneven breast: as round as a ball of a different size in each of eight directions round its top (to the body's
    /// side, up and to the side, up, up and in, in, down and in, down, down and to the side), standing <see cref="Rise"/>
    /// out of the body, with a cliff under it where the underside goes back in.
    /// </summary>
    internal sealed class Truth
    {
        public readonly string Name;

        /// <summary> How far its top stands out from the chest bone, along the place's way out. </summary>
        public readonly float TipDepth;

        public readonly float Rise;

        /// <summary> The radius in each of the eight directions, from the body's side round through up. </summary>
        public readonly float[] Radii;

        /// <summary> Within this far of the top the chest bone carries <see cref="PatchShare"/> of the skin; past it the spine carries all of it, softly between. </summary>
        public const float Patch = 0.06f, PatchShare = 0.7f;

        /// <summary> How deep the cliff under it goes, and how far out from its top the skin is made. </summary>
        public const float Cliff = 0.08f, Reach = 0.135f;

        public Truth(string name, float tipDepth, float rise, float[] radii) => (Name, TipDepth, Rise, Radii) = (name, tipDepth, rise, radii);

        /// <summary> Like the outfit's chest in the game: flat toward the other breast and up, round to the side. </summary>
        public static readonly Truth Outfit = new("A (outfit-like)", 0.153f, 0.068f, [0.08f, 0.10f, 0.14f, 0.18f, 0.18f, 0.11f, 0.10f, 0.08f]);

        /// <summary> Like the Rue+ L top: round, flatter down and in. </summary>
        public static readonly Truth Rue = new("B (Rue+ L-like)", 0.167f, 0.054f, [0.068f, 0.068f, 0.07f, 0.068f, 0.068f, 0.127f, 0.068f, 0.068f]);

        public static readonly Truth[] Both = [Outfit, Rue];

        /// <summary> The radius the way <paramref name="angle"/> goes, in radians from the body's side toward up, between the eight. </summary>
        public float RadiusAt(float angle)
        {
            var at = angle / (MathF.PI / 4f);
            at -= MathF.Floor(at / 8f) * 8f;
            var low = (int)MathF.Floor(at) & 7;
            var share = at - MathF.Floor(at);
            return Radii[low] + (Radii[(low + 1) & 7] - Radii[low]) * share;
        }

        /// <summary> How far from its top the cap meets the body, the way given. </summary>
        public float BaseAt(float angle)
        {
            var radius = RadiusAt(angle);
            var low = radius - Rise;
            return MathF.Sqrt(MathF.Max(radius * radius - low * low, 0f));
        }

        /// <summary> 1 straight down, fading out toward the sides: where the cliff is. </summary>
        public static float CliffAt(float angle)
        {
            var down = -MathF.Sin(angle);
            return DeformMath.SmoothStep(0.45f, 0.75f, down);
        }

        /// <summary> How far below the top the outer skin is, this far out from it the way given. </summary>
        public float DropAt(float beside, float angle)
        {
            var radius = RadiusAt(angle);
            var edge = BaseAt(angle);
            if (beside <= edge)
                return radius - MathF.Sqrt(MathF.Max(radius * radius - beside * beside, 0f));

            return Rise + Cliff * CliffAt(angle) * MathF.Min(1f, (beside - edge) / 0.01f);
        }

        /// <summary> How much of the skin this far from the top the chest bone carries. </summary>
        public static float Carried(float beside) => PatchShare * (1f - DeformMath.SmoothStep(Patch - 0.01f, Patch + 0.01f, beside));
    }

    /// <summary> One breast's frame on the body at rest, in its own model space: its bone, its top, the way out, to the body's side and up. </summary>
    internal readonly record struct Frame(int Sign, string Bone, Vector3 BoneAt, Vector3 Tip, Vector3 Out, Vector3 Side, Vector3 Up)
    {
        public static Frame Of(Truth truth, int sign, Vector3 bone)
        {
            var spot = PartTemplates.NewSpots(PartTemplates.Chest).First(s => s.Bone.EndsWith(sign > 0 ? "_l" : "_r", StringComparison.Ordinal));
            var outward = Vector3.Normalize(spot.Out);
            var side = Vector3.Normalize(Vector3.UnitX * sign - outward * Vector3.Dot(Vector3.UnitX * sign, outward));
            var up = Vector3.UnitY - outward * Vector3.Dot(Vector3.UnitY, outward) - side * Vector3.Dot(Vector3.UnitY, side);
            up = Vector3.Normalize(up);
            return new Frame(sign, spot.Bone, bone, bone + spot.Shift + outward * truth.TipDepth, outward, side, up);
        }

        /// <summary> A point at rest: how far out from the top, and where beside it (to the side, up). </summary>
        public (float Height, float X, float Y) Split(Vector3 point)
        {
            var d = point - Tip;
            return (Vector3.Dot(d, Out), Vector3.Dot(d, Side), Vector3.Dot(d, Up));
        }

        public Vector3 At(float height, float x, float y) => Tip + Out * height + Side * x + Up * y;
    }

    /// <summary> The outer skin of both breasts as a model: every vertex weighted as a body mod weights them, the chest bone carrying the top. </summary>
    internal static MdlGeometry Model(Truth truth, Vector3 left, Vector3 right)
    {
        var maker = new ModelMaker();
        foreach (var (sign, bone) in new[] { (1, left), (-1, right) })
        {
            var frame = Frame.Of(truth, sign, bone);
            var mune = frame.Bone;
            for (var ring = 0; ring * 0.0025f <= Truth.Reach; ring++)
            {
                var beside = ring * 0.0025f;
                var count = ring == 0 ? 1 : 96;
                var share = (int)MathF.Round(Truth.Carried(beside) * 255f);
                (string, int)[] carried = share > 0 ? [(mune, share), ("j_sebo_b", 255 - share)] : [("j_sebo_b", 255)];
                for (var k = 0; k < count; k++)
                {
                    var angle = k * MathF.Tau / count;
                    var (x, y) = (beside * MathF.Cos(angle), beside * MathF.Sin(angle));
                    var at = frame.At(-truth.DropAt(beside, angle), x, y);
                    if (at.X * sign < -0.012f)
                        continue;
                    maker.Add(at, carried);
                }
            }
        }

        return maker.Make();
    }

    /// <summary> The body's skeleton at rest, as the measure reads one. </summary>
    internal static BindPose Bind(FakeCharacter body)
    {
        var bind = new BindPose();
        foreach (var bone in body.Partials[0].Bones)
            bind.Add(bone.Name, bone.Parent, bone.Pos);
        return bind;
    }

    /// <summary> The made-up breasts on a body at rest, as the measure reads a body's models: with its skeleton and both chest bones. </summary>
    internal static SurfaceCloud Cloud(FakeCharacter body, Truth truth, out BindPose bind, out Vector3 left, out Vector3 right)
    {
        bind = Bind(body);
        bind.TryGet("j_mune_l", out left);
        bind.TryGet("j_mune_r", out right);
        var cloud = new SurfaceCloud();
        cloud.Add(Model(truth, left, right), uint.MaxValue, null, bind, 0);
        return cloud;
    }

    /// <summary>
    /// Measures the body's chest places from the made-up breasts as the plugin measures them from a body's models, and
    /// gives the member that measure. Returns what was said of each place.
    /// </summary>
    internal static List<string> Dress(Member member, FakeCharacter body, Truth truth)
    {
        var cloud = Cloud(body, truth, out var bind, out _, out _);
        var surface = new BodySurface();
        var said = new List<string>();
        foreach (var spot in member.Setup.Spots ?? [])
        {
            if (spot.Template != PartTemplates.Chest)
                continue;

            if (SurfaceMeasure.Measure(spot, cloud, bind, out var why) is { } measure)
            {
                surface.Set(spot, measure);
                said.Add($"{spot.Name}: {measure.Depth * 100f:F1} cm out, ball {measure.Round * 100f:F1}, rise {measure.Rise * 100f:F1}, middle moved {measure.Aside.Length() * 100f:F1}");
            }
            else
            {
                said.Add($"{spot.Name}: not measured ({why})");
            }
        }

        member.Surface = surface;
        return said;
    }

    /// <summary>
    /// The made-up breasts on a body as it is posed now: they go along with the spine bone, and their tops with the
    /// chest bones as far as those carry them, as a body's skin goes.
    /// </summary>
    internal sealed unsafe class Posed
    {
        private readonly FakeCharacter body;
        private readonly Truth truth;
        private readonly Frame[] frames;
        private Xform spineRest, spineNow;
        private readonly Xform[] muneRest = new Xform[2], muneNow = new Xform[2];

        public Posed(FakeCharacter body, Truth truth)
        {
            (this.body, this.truth) = (body, truth);
            frames = [Frame.Of(truth, 1, body.Rest("j_mune_l").Pos), Frame.Of(truth, -1, body.Rest("j_mune_r").Pos)];
            Read();
        }

        public Truth Truth => truth;

        public Frame FrameOf(int sign) => frames[sign > 0 ? 0 : 1];

        /// <summary> Takes the bones as they are now: after every frame. </summary>
        public void Read()
        {
            var spine = body.Rest("j_sebo_b");
            spineRest = new Xform(spine.Pos, spine.Rot, spine.Scale);
            spineNow = body.Now("j_sebo_b");
            for (var i = 0; i < 2; i++)
            {
                var bone = body.Rest(frames[i].Bone);
                muneRest[i] = new Xform(bone.Pos, bone.Rot, bone.Scale);
                muneNow[i] = body.Now(frames[i].Bone);
            }
        }

        private static Vector3 Moved(in Xform rest, in Xform now, Vector3 point, bool scaled)
        {
            var local = Vector3.Transform(point - rest.Pos, Quaternion.Conjugate(rest.Rot));
            if (scaled)
                local *= now.Scale.X / MathF.Max(rest.Scale.X, 1e-4f);
            return now.Pos + Vector3.Transform(local, now.Rot);
        }

        private static Vector3 Back(in Xform rest, in Xform now, Vector3 point)
            => rest.Pos + Vector3.Transform(Vector3.Transform(point - now.Pos, Quaternion.Conjugate(now.Rot)), rest.Rot);

        /// <summary> Where a point in the world was on the body at rest, as the skin there has moved since. </summary>
        private Vector3 AtRest(int side, Vector3 model)
        {
            var y = Back(spineRest, spineNow, model);
            var x = y;
            var frame = frames[side];
            // Step by step, half way at a time: how much the chest bone carries changes quickly at the edge of what it carries.
            for (var k = 0; k < 24; k++)
            {
                var (_, fx, fy) = frame.Split(x);
                var share = Truth.Carried(MathF.Sqrt(fx * fx + fy * fy));
                var withSpine = Moved(spineRest, spineNow, x, false);
                var withBone = Moved(muneRest[side], muneNow[side], x, true);
                var extra = Vector3.Transform(withBone - withSpine, Quaternion.Conjugate(Quaternion.Normalize(spineNow.Rot * Quaternion.Conjugate(spineRest.Rot))));
                var next = y - extra * share;
                if (Vector3.DistanceSquared(next, x) < 1e-10f)
                    break;
                x += (next - x) * 0.5f;
            }

            return x;
        }

        private Vector3 ToModel(Vector3 world)
        {
            Vector3 position = body.Skel->Transform.Position;
            Quaternion rotation = body.Skel->Transform.Rotation;
            Vector3 scale = body.Skel->Transform.Scale;
            return Vector3.Transform(world - position, Quaternion.Conjugate(rotation)) / scale;
        }

        private float WorldScale => body.Skel->Transform.Scale.X;

        /// <summary>
        /// How far a point in the world is outside the breasts, along the skin's own way out there, in metres; below zero
        /// inside them. Large where it is nowhere near them.
        /// </summary>
        public float Distance(Vector3 world)
        {
            var model = ToModel(world);
            var best = float.MaxValue;
            for (var side = 0; side < 2; side++)
            {
                var frame = frames[side];
                if (model.X * frame.Sign < -0.03f)
                    continue;
                var rest = AtRest(side, model);
                if (rest.X * frame.Sign < 0f)
                    continue;
                best = MathF.Min(best, AtRestDistance(frame, rest));
            }

            return best < float.MaxValue ? best * WorldScale : float.MaxValue;
        }

        /// <summary> How far below the top the skin is at a point beside it, to the side and up. </summary>
        private float Drop(float x, float y) => truth.DropAt(MathF.Sqrt(x * x + y * y), MathF.Atan2(y, x));

        private float AtRestDistance(in Frame frame, Vector3 point)
        {
            var (height, x, y) = frame.Split(point);
            var beside = MathF.Sqrt(x * x + y * y);
            if (beside > Truth.Reach)
                return float.MaxValue;

            var angle = MathF.Atan2(y, x);
            var edge = truth.BaseAt(angle);
            var inward = MathF.Cos(angle) < -0.38f;
            float skin, bottom;
            if (beside <= edge)
                (skin, bottom) = (-Drop(x, y), -truth.Rise - 0.03f);
            else if (inward)
                (skin, bottom) = (-truth.Rise, -truth.Rise - 0.03f);
            else
                return float.MaxValue;

            const float e = 0.002f;
            var gx = (Drop(x + e, y) - Drop(x - e, y)) / (2f * e);
            var gy = (Drop(x, y + e) - Drop(x, y - e)) / (2f * e);
            if (beside > edge)
                gx = gy = 0f;
            var facing = 1f / MathF.Sqrt(1f + gx * gx + gy * gy);
            if (height >= bottom)
                return (height - skin) * facing;
            return bottom - height;
        }

        /// <summary> True when a point in the world lies over a breast, at rest: within where its cap meets the body, the way it is from the top. </summary>
        public bool OverCap(Vector3 world)
        {
            var model = ToModel(world);
            for (var side = 0; side < 2; side++)
            {
                if (model.X * frames[side].Sign < -0.03f)
                    continue;
                var (_, x, y) = frames[side].Split(AtRest(side, model));
                if (MathF.Sqrt(x * x + y * y) <= truth.BaseAt(MathF.Atan2(y, x)))
                    return true;
            }

            return false;
        }

        /// <summary> How far beside the nearer breast's top a point in the world is, at rest, in metres. </summary>
        public float Beside(Vector3 world)
        {
            var model = ToModel(world);
            var best = float.MaxValue;
            for (var side = 0; side < 2; side++)
            {
                if (model.X * frames[side].Sign < -0.03f)
                    continue;
                var (_, x, y) = frames[side].Split(AtRest(side, model));
                best = MathF.Min(best, MathF.Sqrt(x * x + y * y));
            }

            return best * WorldScale;
        }

        /// <summary> The outer skin at rest, this far beside the top of one breast (to the side and up), as a point of the body's model space. For the checks of the measure. </summary>
        public Vector3 SkinAt(int sign, float x, float y) => FrameOf(sign).At(-Drop(x, y), x, y);
    }

    /// <summary> How far a hand and its arm go into the breasts, in metres (below zero: that far off them), and how far the palm is above them. </summary>
    internal record struct Depth(float Palm, float Fingers, float Forearm, float Upper, float Gap)
    {
        public static readonly Depth None = new(float.MinValue, float.MinValue, float.MinValue, float.MinValue, float.MaxValue);

        public readonly float Arm => MathF.Max(Forearm, Upper);

        public static Depth Most(Depth a, Depth b)
            => new(MathF.Max(a.Palm, b.Palm), MathF.Max(a.Fingers, b.Fingers), MathF.Max(a.Forearm, b.Forearm), MathF.Max(a.Upper, b.Upper), float.IsNaN(b.Gap) ? a.Gap : float.IsNaN(a.Gap) ? b.Gap : MathF.Min(a.Gap, b.Gap));
    }

    /// <summary> Every point the hand's palm is looked at: a grid of three by three on its core, and its four corners. </summary>
    internal static IEnumerable<Vector3> PalmPoints(HandBody hand)
    {
        var p = hand.Palm;
        foreach (var s in new[] { 0f, 0.2f, 0.5f, 0.8f, 1f })
        {
            foreach (var u in new[] { 0f, 0.2f, 0.5f, 0.8f, 1f })
            {
                var corner = (s == 0f || s == 1f) && (u == 0f || u == 1f);
                var inside = s is > 0f and < 1f && u is > 0f and < 1f;
                if (!corner && !inside)
                    continue;
                var wrist = Vector3.Lerp(p[0], p[1], u);
                var knuckles = Vector3.Lerp(p[3], p[2], u);
                yield return Vector3.Lerp(wrist, knuckles, s);
            }
        }
    }

    /// <summary> How far a hand of a body, as posed now, goes into the made-up breasts of another body (or its own). </summary>
    internal static Depth Into(Posed truth, HandBody hand, bool arm = true, bool fingertips = false)
    {
        var (palm, gap) = (float.MinValue, float.MaxValue);
        foreach (var q in PalmPoints(hand))
        {
            var d = truth.Distance(q);
            if (d >= float.MaxValue)
                continue;
            palm = MathF.Max(palm, hand.PalmRadius - d);
            gap = MathF.Min(gap, d - hand.PalmRadius);
        }

        // Above the skin only counts where the palm's middle is over a breast, within 8 cm of its top and inside where it
        // meets the body: past that the hand may lie on the body beside it, which is not made here. A hand that rests on
        // its fingertips (a pet from in front) rests on the skin all the same.
        var middle = (hand.Palm[0] + hand.Palm[1] + hand.Palm[2] + hand.Palm[3]) * 0.25f;
        if (fingertips)
        {
            foreach (var f in hand.Fingers)
            {
                var d = truth.Distance(f.To);
                if (d < float.MaxValue)
                    gap = MathF.Min(gap, d - f.Radius);
            }
        }

        if (gap >= float.MaxValue || truth.Beside(middle) > 0.08f || !truth.OverCap(middle))
            gap = float.NaN;

        // Each finger piece at its two ends and its middle; but not a finger's base joint, which is the palm's, nor the
        // thumb's first piece, which is the ball of the thumb: part of the palm, and nothing a finger's joints can move.
        var fingers = float.MinValue;
        foreach (var f in hand.Fingers)
        {
            if (f.Name == "oya0")
                continue;
            foreach (var s in f.Name.EndsWith('0') ? [0.5f, 1f] : new[] { 0f, 0.5f, 1f })
            {
                var d = truth.Distance(Vector3.Lerp(f.From, f.To, s));
                if (d < float.MaxValue)
                    fingers = MathF.Max(fingers, f.Radius - d);
            }
        }

        var (forearm, upper) = (float.MinValue, float.MinValue);
        if (arm)
        {
            var length = hand.PalmLength;
            for (var k = 0; k < 10; k++)
            {
                // The forearm up to a fifth short of the wrist: what lies past that is next to the palm, which counts on its own.
                var s = 0.8f * k / 9f;
                var d = truth.Distance(Vector3.Lerp(hand.Elbow, hand.Wrist, s));
                if (d < float.MaxValue)
                    forearm = MathF.Max(forearm, (0.24f + (0.16f - 0.24f) * s) * length - d);

                // The upper arm from a third of the way out: by the shoulder it is the armpit's, beside the breast whatever the arm does.
                var u = 0.3f + 0.7f * k / 9f;
                d = truth.Distance(Vector3.Lerp(hand.Shoulder, hand.Elbow, u));
                if (d < float.MaxValue)
                    upper = MathF.Max(upper, (0.32f + (0.26f - 0.32f) * u) * length - d);
            }
        }

        return new Depth(palm, fingers, forearm, upper, gap);
    }
}
