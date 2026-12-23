using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Preview;
using Entwine.Tests;
using FFXIVClientStructs.Havok.Animation.Rig;

namespace Entwine.WebPreview;

/// <summary> Draws the scene behind the plugin's windows: the floor, and the two as bones the way Blender shows them, eight flat sides with a ball
/// at each joint, lit up where Entwine moves them. </summary>
internal sealed unsafe class Bones
{
    private static readonly Vector3 Lit = new(1f, 0.86f, 0.42f);

    /// <summary> Where the light comes from, and the way shadows fall on the floor. </summary>
    private static readonly Vector3 Sun = Vector3.Normalize(new Vector3(0.55f, 1.35f, 0.8f));
    private static readonly Vector3 SkyTop = new(0.150f, 0.165f, 0.235f), SkyBottom = new(0.078f, 0.071f, 0.110f);

    /// <summary> One flat side of a bone, or with <see cref="Ball"/> above zero a joint at A that wide, as it shows on the picture. </summary>
    private readonly record struct Side(float Depth, Vector2 A, Vector2 B, Vector2 C, uint Colour, float Ball, uint Edge);

    private readonly List<Side> sides = new();
    private readonly List<(Vector2 A, Vector2 B, Vector2 C, Vector2 D)> shadows = new();
    private readonly Dictionary<(Body, int, int), float> moved = new();

    /// <summary> Writes each bone's name beside it. </summary>
    public bool Names;

    private static uint Colour(Vector3 rgb, float alpha)
        => ImGui.GetColorU32(new Vector4(Vector3.Clamp(rgb, Vector3.Zero, Vector3.One), Math.Clamp(alpha, 0f, 1f)));

    public static void Floor(ImDrawListPtr list, Camera camera, float scale)
    {
        var (top, bottom) = (Colour(SkyTop, 1f), Colour(SkyBottom, 1f));
        list.AddRectFilledMultiColor(Vector2.Zero, camera.Size, top, top, bottom, bottom);

        // Lines half a metre apart, fading out with the distance from the middle.
        const float wide = 4.5f, step = 0.5f;
        for (var at = -wide; at <= wide + 0.01f; at += step)
        {
            for (var along = -wide; along < wide - 0.01f; along += step)
            {
                var fade = 1f - new Vector2(at, along + step * 0.5f).Length() / wide;
                if (fade <= 0f)
                    continue;

                var colour = Colour(new Vector3(0.60f, 0.62f, 0.80f), 0.30f * fade * fade);
                if (camera.Line(new Vector3(at, 0f, along), new Vector3(at, 0f, along + step), out var a, out var b))
                    list.AddLine(a, b, colour, scale);
                if (camera.Line(new Vector3(along, 0f, at), new Vector3(along + step, 0f, at), out a, out b))
                    list.AddLine(a, b, colour, scale);
            }
        }
    }

    /// <summary> The ring under a body, to drag it by, with a dot at its back to turn it. </summary>
    public static void Ring(ImDrawListPtr list, Camera camera, float scale, Vector3 at, float yaw, float size, Vector3 colour, bool over, bool overDot)
    {
        const int parts = 40;
        Vector2? last = null;
        for (var k = 0; k <= parts; k++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * k / parts);
            var point = camera.Project(at + new Vector3(sin, 0f, cos) * (Stage.RingWide * size));
            if (last is { } from && point is { } to)
                list.AddLine(from, to, Colour(colour, over ? 0.95f : 0.45f), (over ? 2.6f : 1.7f) * scale);
            last = point;
        }

        if (camera.Project(Stage.DotOf(at, yaw, size)) is { } dot)
            list.AddCircleFilled(dot, (overDot ? 7.5f : 5.5f) * scale, Colour(colour, overDot ? 1f : 0.85f));
    }

    // ---- the bones --------------------------------------------------------------------------------------------------------------------------------------------

    public void Add(Camera camera, Body body, Vector3 colour)
    {
        var skeleton = body.Character.Skel;
        for (var p = 0; p < body.Character.Partials.Length; p++)
        {
            var bones = body.Character.Partials[p].Bones;
            var pose = (hkaPose*)(nint)(skeleton->PartialSkeletons + p)->HavokPoses[0];
            for (var i = 0; i < bones.Count; i++)
            {
                var (name, parent) = (bones[i].Name, bones[i].Parent);
                if (parent < 0 || name == "n_hara" || name.StartsWith("j_f_hoho", StringComparison.Ordinal))
                    continue;

                if (name.StartsWith("j_mimi", StringComparison.Ordinal))
                {
                    // An ear: from the top of the head, up and out.
                    var side = name.EndsWith('l') ? 1f : -1f;
                    Bone(camera, On(body, pose, i, new Vector3(side * -0.04f, -0.018f, 0f)), On(body, pose, i, new Vector3(side * 0.018f, 0.07f, 0f)), colour, Moved(body, pose, p, i, bones));
                    continue;
                }

                if (name == "j_kami_a")
                {
                    // The head: one bone up to its top, in place of the hair.
                    Bone(camera, On(body, pose, parent, Vector3.Zero), On(body, pose, parent, new Vector3(0f, 0.16f, 0.005f)), colour, 0f);
                    continue;
                }

                var (from, to) = (On(body, pose, parent, Vector3.Zero), On(body, pose, i, Vector3.Zero));
                Bone(camera, from, to, colour, Moved(body, pose, p, i, bones));

                // The last bone of a finger or the tail has no next one to point at: it goes on the way it came.
                if (Fine(name) && !bones.Exists(b => b.Parent == i) && !name.StartsWith("j_f_", StringComparison.Ordinal))
                    Bone(camera, to, to + (to - from) * 0.75f, colour, Moved(body, pose, p, i, bones));
            }
        }
    }

    /// <summary> One bone: four long sides from its root to its tip and four short ones, widest a little way up from the root. </summary>
    private void Bone(Camera camera, Vector3 root, Vector3 tip, Vector3 colour, float lit)
    {
        var line = tip - root;
        var length = line.Length();
        if (length < 0.004f || camera.Project(root) is not { } r || camera.Project(tip) is not { } t)
            return;

        var way = line / length;
        var one = Vector3.Normalize(Vector3.Cross(way, MathF.Abs(way.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        var two = Vector3.Cross(way, one);
        var wide = Math.Clamp(length * 0.125f, 0.0042f, 0.027f);
        var waist = root + line * 0.16f;
        ReadOnlySpan<Vector3> round = [waist + one * wide, waist + two * wide, waist - one * wide, waist - two * wide];
        Span<Vector2> shown = stackalloc Vector2[4];
        for (var k = 0; k < 4; k++)
        {
            if (camera.Project(round[k]) is not { } at)
                return;

            shown[k] = at;
        }

        var own = Vector3.Lerp(Vector3.Lerp(colour, Vector3.One, 0.10f), Lit, lit * 0.85f);
        for (var k = 0; k < 4; k++)
        {
            var next = (k + 1) % 4;
            Flat(camera, round[k], round[next], tip, shown[k], shown[next], t, own, lit, way);
            Flat(camera, round[next], round[k], root, shown[next], shown[k], r, own, lit, way);
        }

        // A ball at both ends, as big as fits the bone.
        var ball = wide * 0.42f;
        foreach (var (at, on) in new[] { (root, r), (tip, t) })
        {
            var depth = camera.Depth(at);
            var size = ball * camera.Metre(depth);
            if (size > 0.8f)
                sides.Add(new Side(depth - ball, on, default, default, Colour(own * 0.92f, 1f), size, Colour(own * 0.45f, 1f)));
        }

        // Its shadow: the same shape laid flat.
        if (camera.Project(Shadow(root)) is { } a && camera.Project(Shadow(tip)) is { } c)
        {
            var aside = Vector3.Cross(Shadow(tip) - Shadow(root), Vector3.UnitY);
            aside = aside.LengthSquared() > 1e-8f ? Vector3.Normalize(aside) * wide : Vector3.Zero;
            if (camera.Project(Shadow(waist) + aside) is { } b && camera.Project(Shadow(waist) - aside) is { } d)
                shadows.Add((a, b, c, d));
        }
    }

    private void Flat(Camera camera, Vector3 a, Vector3 b, Vector3 c, Vector2 sa, Vector2 sb, Vector2 sc, Vector3 colour, float lit, Vector3 way)
    {
        // The side faces away from the bone's middle line; one that faces away from the eye does not show.
        var middle = (a + b + c) / 3f;
        var facing = Vector3.Normalize(Vector3.Cross(b - a, c - a));
        if (Vector3.Dot(facing, (a + b) * 0.5f - c - way * Vector3.Dot((a + b) * 0.5f - c, way)) < 0f)
            facing = -facing;
        if (Vector3.Dot(facing, camera.Eye - middle) <= 0f)
            return;

        var light = 0.46f + 0.16f * facing.Y + 0.52f * MathF.Max(Vector3.Dot(facing, Sun), 0f) + 0.22f * lit;
        sides.Add(new Side(camera.Depth(middle), sa, sb, sc, Colour(colour * light, 1f), 0f, Colour(colour * light * 0.62f, 0.9f)));
    }

    private static Vector3 Shadow(Vector3 point) => new(point.X - Sun.X * point.Y / Sun.Y, 0f, point.Z - Sun.Z * point.Y / Sun.Y);

    /// <summary> Draws what was added, the furthest first, on top of its shadow. </summary>
    public void Draw(ImDrawListPtr list, Camera camera, float scale)
    {
        // One even shadow however many bones it is of: solid, a darker shade of the floor there.
        foreach (var (a, b, c, d) in shadows)
        {
            var shade = Colour(Vector3.Lerp(SkyTop, SkyBottom, Math.Clamp((a.Y + c.Y) * 0.5f / MathF.Max(camera.Size.Y, 1f), 0f, 1f)) * 0.55f, 1f);
            list.AddTriangleFilled(a, b, c, shade);
            list.AddTriangleFilled(a, c, d, shade);
        }

        shadows.Clear();
        sides.Sort(static (a, b) => b.Depth.CompareTo(a.Depth));

        // Side by side without the soft edges ImGui gives a shape, or a line of floor would show between them; the picture itself is smoothed.
        var flags = list.Flags;
        list.Flags &= ~ImDrawListFlags.AntiAliasedFill;
        foreach (var side in sides)
        {
            if (side.Ball > 0f)
            {
                list.AddCircleFilled(side.A, side.Ball + 0.7f * scale, side.Edge, 14);
                list.AddCircleFilled(side.A, side.Ball, side.Colour, 14);
                continue;
            }

            list.AddTriangleFilled(side.A, side.B, side.C, side.Colour);
            if (Vector2.DistanceSquared(side.A, side.B) > 9f * scale * scale)
            {
                list.AddLine(side.A, side.C, side.Edge, 0.8f * scale);
                list.AddLine(side.B, side.C, side.Edge, 0.8f * scale);
            }
        }

        list.Flags = flags;
        sides.Clear();
    }

    private static bool Fine(string bone)
    {
        foreach (var stem in new[] { "_oya_", "_hito_", "_naka_", "_kusu_", "_ko_", "j_f_", "sippo" })
        {
            if (bone.Contains(stem, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary> A point beside a bone, in the bone's own directions, where that is in the world. </summary>
    private static Vector3 On(Body body, hkaPose* pose, int bone, Vector3 beside)
    {
        var t = pose->ModelPose.Data + bone;
        var turn = new Quaternion(t->Rotation.X, t->Rotation.Y, t->Rotation.Z, t->Rotation.W);
        return body.Character.World(new Vector3(t->Translation.X, t->Translation.Y, t->Translation.Z) + Vector3.Transform(beside, turn));
    }

    /// <summary> How far the engine has a bone from where the animation has it, against the bone it hangs on: 1 from about 20 degrees or 2 cm on, eased. </summary>
    private float Moved(Body body, hkaPose* pose, int partial, int index, List<FakeBone> bones)
    {
        var (own, parent) = (bones[index], bones[index].Parent);
        if (parent < 0)
            return 0f;

        var above = bones[parent];
        var now = pose->ModelPose.Data + index;
        var over = pose->ModelPose.Data + parent;
        var back = Quaternion.Conjugate(new Quaternion(over->Rotation.X, over->Rotation.Y, over->Rotation.Z, over->Rotation.W));
        var turn = back * new Quaternion(now->Rotation.X, now->Rotation.Y, now->Rotation.Z, now->Rotation.W);
        var shift = Vector3.Transform(new Vector3(now->Translation.X - over->Translation.X, now->Translation.Y - over->Translation.Y, now->Translation.Z - over->Translation.Z), back);
        var was = Quaternion.Conjugate(above.Rot);
        var apart = 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(turn, was * own.Rot)))) * 180f / MathF.PI;
        var off = Vector3.Distance(shift, Vector3.Transform(own.Pos - above.Pos, was));
        var want = Math.Clamp(MathF.Max((apart - 1f) / 19f, (off - 0.001f) / 0.019f), 0f, 1f);
        var key = (body, partial, index);
        return moved[key] = moved.TryGetValue(key, out var before) ? before + (want - before) * 0.18f : want;
    }

    /// <summary> The names of the bones: the big ones, and all of those round the mouse. </summary>
    public static void Label(ImDrawListPtr list, Camera camera, ImFontPtr font, float scale, Body body, Vector3 colour)
    {
        var mouse = ImGui.GetMousePos();
        var size = 12.5f * scale;
        for (var p = 0; p < body.Character.Partials.Length; p++)
        {
            foreach (var bone in body.Character.Partials[p].Bones)
            {
                if ((p > 0 && bone.Parent < 0) || camera.Project(body.Character.WorldNow(bone.Name, p)) is not { } at)
                    continue;

                var close = 1f - Math.Clamp((Vector2.Distance(at, mouse) - 30f * scale) / (70f * scale), 0f, 1f);
                var alpha = MathF.Max(p == 0 && !Fine(bone.Name) ? 0.55f : 0f, close);
                if (alpha < 0.05f)
                    continue;

                var from = at + new Vector2(9f, -6f) * scale;
                list.AddText(font, size, from + new Vector2(scale), Colour(Vector3.Zero, alpha * 0.8f), bone.Name);
                list.AddText(font, size, from, Colour(Vector3.Lerp(colour, Vector3.One, 0.55f), alpha), bone.Name);
            }
        }
    }
}
