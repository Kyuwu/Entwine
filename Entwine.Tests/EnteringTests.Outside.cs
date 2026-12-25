using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> A plug kept out of a body (the menu's Outside, a pull-out at the climax) lies along it, on the made-up skeletons. </summary>
internal static partial class EnteringTests
{
    public static void RunOutside(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
            ComesOutAndLiesAlong(t, fps);
        FaceToFace(t);
        TheOtherNotDrawn(t);
        ByTheRealSkin(t);
        StrokesSlideIt(t);
        SteadyThroughAClimax(t);
        BackInAgain(t);
        CountsAsWith(t);
        OutsideNeverWithoutAdult(t);
        NotForOneFrame(t);
        AimedAtAPlace(t);
        StraightBesideAMouth(t);
    }

    /// <summary> Pulled out of a mouth, the plug stays straight: its bones as the animation has them, the whole turned at its root past a cheek, as little as
    /// keeps it out of the mouth and off the face, and held so while the face comes and goes as in strokes. By the bones and by the face's real skin, at 30, 60
    /// and 144 fps; let back in, it goes into the mouth again. </summary>
    private static void StraightBesideAMouth(T t)
    {
        var said = new List<string>();
        var ok = true;
        foreach (var skinned in new[] { false, true })
        {
            foreach (var fps in new[] { 30f, 60f, 144f })
            {
                var dt = 1f / fps;
                var (world, a, b, plugBody, face) = MouthScene();
                using var keepPlug = plugBody;
                using var keepFace = face;
                MouthGlide(world, face, 0.40f, 0.09f, 1.5f, fps);
                world.Run((int)fps, dt);
                var plug = a.Plugs[0];
                var mouth = MouthOf(b);
                var wasIn = ReferenceEquals(plug.Target, mouth) && plug.Weight > 0.9f;
                TouchSkin? measure = null;
                if (skinned)
                {
                    WholeSkin? skin = null;
                    world.BeforeStep = () => skin ??= RealSkinTests.BodySkin(world.Editors[1]);
                    world.Frame(dt);
                    world.BeforeStep = null;
                    b.Surface = new BodySurface { WholeSkin = skin };
                    measure = new TouchSkin(skin!);
                }

                // Measured within the frame, while the face's bones can be read: how far the shaft keeps out past its first 3 cm, of the skin or of a ball round
                // the head as its bones have it, past its own thickness and the gap.
                var keep = LinkEngine.ShaftRadiusUsual + 0.003f;
                var (least, stamp) = (float.MaxValue, 10L);
                world.AfterStep = () =>
                {
                    if (plug.OutWeight < 0.98f || world.Editors.Count < 2)
                        return;

                    var editor = world.Editors[1];
                    var frame = BodyFrame.OfFace(editor, BodyFrame.Of(editor));
                    var skinOn = measure != null && measure.Begin(editor, ++stamp);
                    var (middle, radius) = (Vector3.Zero, 0f);
                    if (!skinOn && BodyFrame.At(editor, "j_kao", out var head) && BodyFrame.At(editor, "j_f_hoho_l", out var cheek))
                    {
                        var at = editor.ToModel(mouth.WorldPos);
                        middle = head + frame.Up * 0.07f;
                        radius = MathF.Max(Vector3.Distance(at, middle), Vector3.Distance(cheek, middle) + 0.015f);
                        middle = editor.ToWorld(middle);
                    }

                    var chain = ChainOf(plugBody);
                    var gone = 0f;
                    for (var i = 0; i + 1 < chain.Length; i++)
                    {
                        for (var s = 0; s < 4; s++)
                        {
                            var p = Vector3.Lerp(chain[i], chain[i + 1], s / 4f);
                            if (gone + Vector3.Distance(chain[i], chain[i + 1]) * s / 4f >= 0.03f)
                                least = MathF.Min(least, skinOn ? measure!.Distance(p, out _, TouchSkin.SkipArms) - keep : Vector3.Distance(p, middle) - radius - keep);
                        }

                        gone += Vector3.Distance(chain[i], chain[i + 1]);
                    }
                };

                // The animation's strokes go on as if it were in: the mouth comes from 12 to 7 cm before the plug's base and back, once a second.
                a.KeepOut = b;
                var before = ChainOf(plugBody);
                var (jump, still, bend, mouthOff, felt, kept) = (0f, 0f, 0f, float.MaxValue, 0f, true);
                for (var k = 0; k < (int)(4f * fps); k++)
                {
                    var stroke = 0.5f - 0.5f * MathF.Cos(k * dt * 2f * MathF.PI);
                    face.Place(FaceMouthAt(0.12f - 0.05f * stroke), 180f, 1f);
                    world.Frame(dt);
                    var now = ChainOf(plugBody);
                    for (var i = 0; i < now.Length; i++)
                        jump = MathF.Max(jump, Vector3.Distance(now[i], before[i]) / dt);
                    if (k * dt >= 1.5f)
                        still = MathF.Max(still, Vector3.Distance(now[^1], before[^1]) / dt);
                    before = now;
                    felt = MathF.Max(felt, a.Sensitive);
                    if (plug.OutWeight < 0.98f)
                        continue;

                    kept &= plug.Target == null && ReferenceEquals(plug.OutOf, mouth) && plug.OutStraight && plug.OutSolved && plug.OutOnSkin == skinned;
                    for (var i = 2; i < now.Length; i++)
                        bend = MathF.Max(bend, MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(now[i] - now[i - 1]), Vector3.Normalize(now[i - 1] - now[i - 2])), -1f, 1f)) * 180f / MathF.PI);
                    for (var i = 0; i + 1 < now.Length; i++)
                    {
                        var piece = now[i + 1] - now[i];
                        var along = Math.Clamp(Vector3.Dot(mouth.WorldPos - now[i], piece) / MathF.Max(piece.LengthSquared(), 1e-12f), 0f, 1f);
                        mouthOff = MathF.Min(mouthOff, Vector3.Distance(now[i] + piece * along, mouth.WorldPos));
                    }
                }

                world.AfterStep = null;
                var turned = plug.OutSwing * 180f / MathF.PI;
                a.KeepOut = null;
                var back = float.NaN;
                for (var k = 0; k < (int)(3f * fps) && float.IsNaN(back); k++)
                {
                    face.Place(FaceMouthAt(0.09f), 180f, 1f);
                    world.Frame(dt);
                    if (ReferenceEquals(plug.Target, mouth) && plug.Weight > 0.9f)
                        back = (k + 1) * dt;
                }

                world.Run((int)(0.5f * fps), dt);
                // Off the face it keeps its thickness and the gap; as the turn comes up it may touch for a moment, a millimetre in at the most.
                var fine = wasIn && kept && jump < 2.5f && still < 0.15f && bend < 1f && mouthOff > 0.04f && least > -0.004f && least < 0.015f && felt > 0.01f
                           && back < 2f && plug.OutWeight == 0f && !plug.OutStraight;
                ok &= fine;
                said.Add($"{(skinned ? "by the real skin" : "by the bones")} at {fps:F0} fps: turned {turned:F0} deg, at most {jump:F2} m/s on the way out and {still:F2} m/s once held, "
                         + $"bends {bend:F1} deg, {mouthOff * 100f:F1} cm off the mouth, {least * 1000f:F0} mm off the face past its thickness at the nearest, felt {felt:F2}, back in {back:F2} s{(fine ? string.Empty : " (WRONG)")}");
            }
        }

        t.Check($"outside, a mouth: pulled out, the plug stays straight, turned at its root past a cheek as little as keeps it out of the mouth and off the face, "
                + $"and holds still while the face comes and goes; let back in, it goes in again ({string.Join("; ", said)})", ok);
    }

    /// <summary> Where the plug's bones were written, in the world, with the end past its last bone. </summary>
    private static Vector3[] ChainOf(FakeCharacter plugBody)
    {
        var chain = new Vector3[PlugBones.Length + 1];
        for (var i = 0; i < PlugBones.Length; i++)
            chain[i] = plugBody.WorldNow(PlugBones[i]);
        var last = plugBody.Now(PlugBones[^1]);
        chain[^1] = plugBody.World(last.Pos + Vector3.Transform(Vector3.UnitZ, last.Rot) * 0.025f);
        return chain;
    }

    /// <summary> How far a point is from a line of points. </summary>
    private static float OffLine(ReadOnlySpan<Vector3> line, Vector3 point)
    {
        var best = float.MaxValue;
        for (var i = 0; i + 1 < line.Length; i++)
        {
            var ab = line[i + 1] - line[i];
            var along = Math.Clamp(Vector3.Dot(point - line[i], ab) / MathF.Max(ab.LengthSquared(), 1e-12f), 0f, 1f);
            best = MathF.Min(best, Vector3.Distance(point, line[i] + ab * along));
        }

        return best;
    }

    /// <summary> The line a plug lies along, in the world. </summary>
    private static Vector3[] LineOf(PlugState plug)
    {
        var line = new Vector3[plug.OutLineCount];
        for (var i = 0; i < line.Length; i++)
            line[i] = plug.Owner.Editor!.ToWorld(plug.OutLine[i]);
        return line;
    }

    /// <summary> A made-up body's own directions in the world, from its hips, spine and legs as they are now. </summary>
    private static (Vector3 Hips, Vector3 Side, Vector3 Up, Vector3 Front) FrameOf(FakeCharacter body)
    {
        var hips = body.WorldNow("j_kosi");
        var up = Vector3.Normalize(body.WorldNow("j_sebo_c") - hips);
        var front = Vector3.Normalize(Vector3.Cross(body.WorldNow("j_asi_a_l") - body.WorldNow("j_asi_a_r"), up));
        return (hips, Vector3.Normalize(Vector3.Cross(up, front)), up, front);
    }

    /// <summary> How deep a point is under the skin of a body's back or front, by its spine and a trunk 8 cm deep: above 0 is inside. </summary>
    private static float InsideTrunk(FakeCharacter body, Vector3 world)
    {
        var side = FrameOf(body).Side;
        var deepest = float.MinValue;
        ReadOnlySpan<string> spine = ["j_kosi", "j_sebo_a", "j_sebo_b", "j_sebo_c"];
        for (var i = 0; i + 1 < spine.Length; i++)
        {
            var (a, b) = (body.WorldNow(spine[i]), body.WorldNow(spine[i + 1]));
            var ab = b - a;
            var along = Math.Clamp(Vector3.Dot(world - a, ab) / MathF.Max(ab.LengthSquared(), 1e-12f), 0f, 1f);
            var off = world - (a + ab * along);
            off -= side * Vector3.Dot(off, side);
            deepest = MathF.Max(deepest, 0.08f - off.Length());
        }

        return deepest;
    }

    private static void ComesOutAndLiesAlong(T t, float fps)
    {
        var dt = 1f / fps;
        var (world, a, b, plugBody, body) = BentScene(fps);
        using var ownedPlug = plugBody;
        using var ownedBody = body;
        var plug = a.Plugs[0];
        var vagina = b.Sockets[0];
        var wasIn = ReferenceEquals(plug.Target, vagina) && plug.Weight > 0.99f && plug.Depth > 0.05f;

        a.KeepOut = b;
        var before = ChainOf(plugBody);
        var jump = 0f;
        var outAfter = float.NaN;
        var deepest = float.MinValue;
        for (var k = 0; k < (int)(2f * fps); k++)
        {
            world.Frame(dt);
            var now = ChainOf(plugBody);
            for (var i = 0; i < now.Length; i++)
                jump = MathF.Max(jump, Vector3.Distance(now[i], before[i]) / dt);
            before = now;
            if (float.IsNaN(outAfter) && plug.Target == null && plug.OutWeight > 0.95f)
                outAfter = (k + 1) * dt;
            if (plug.OutWeight > 0.98f)
            {
                foreach (var point in now)
                    deepest = MathF.Max(deepest, InsideTrunk(body, point));
            }
        }

        var chain = ChainOf(plugBody);
        var line = LineOf(plug);
        var off = 0f;
        for (var i = 2; i < chain.Length; i++)
            off = MathF.Max(off, OffLine(line, chain[i]));

        t.Check($"outside, {fps:F0} fps: kept out of the body it was in, the plug lets go of the vagina and takes no other socket; {outAfter:F2} s later it lies outside (strength {plug.OutWeight:F2}), moving at most {jump:F2} m/s on the way",
            wasIn && plug.Target == null && plug.Weight < 0.01f && ReferenceEquals(plug.OutOf, vagina) && plug.OutSolved && plug.OutWeight > 0.98f && outAfter < 1.2f && jump < 1.5f);

        t.Check($"outside, {fps:F0} fps: from behind it lies over the back side (side {plug.OutSide}), {plug.OutAlong * 100f:F1} cm of it along the body, its bones at most {off * 1000f:F1} mm from the line and never under the skin ({deepest * 1000f:F1} mm)",
            plug.OutSide == -1 && plug.OutAlong > 0.06f && off < 0.02f && deepest < 0.004f && plug.Depth == 0f);
    }

    /// <summary> The body it lies along is not drawn for a while: a moment, and it goes on lying there; longer, and it comes off softly, with no jump. </summary>
    private static void TheOtherNotDrawn(T t)
    {
        const float fps = 60f;
        var (world, a, b, plugBody, body) = BentScene(fps);
        using var ownedPlug = plugBody;
        using var ownedBody = body;
        var plug = a.Plugs[0];
        a.KeepOut = b;
        world.Run(150);
        var lay = plug.OutWeight;
        world.Away.Add(body);
        world.Run(20);
        var brief = plug.OutWeight;
        var (before, jump) = (ChainOf(plugBody), 0f);
        for (var k = 0; k < 160; k++)
        {
            world.Frame(1f / fps);
            var now = ChainOf(plugBody);
            for (var i = 0; i < now.Length; i++)
                jump = MathF.Max(jump, Vector3.Distance(now[i], before[i]) * fps);
            before = now;
        }

        var gone = plug.OutWeight;
        world.Away.Remove(body);
        world.Run(150);
        t.Check($"outside, the other not drawn: for a moment it goes on lying there ({lay:F2} then {brief:F2}); for longer it comes off ({gone:F2}), moving at most {jump:F2} m/s; drawn again it lies there again ({plug.OutWeight:F2})",
            lay > 0.98f && brief > 0.98f && gone == 0f && jump < 1.5f && plug.OutWeight > 0.98f);
    }

    /// <summary> A body on its back before the plug, its head away from it and its legs hanging down: its vagina this far before the plug's base, facing it. </summary>
    private static FakeCharacter Supine(float distance) => Bent(Body(new Vector3(0f, -0.08f, 0.15f + distance), 180f), -90f);

    private static void FaceToFace(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Supine(0.04f);
        var (world, a, b) = Scene(plugBody, body);
        world.Run(120);
        var plug = a.Plugs[0];
        var into = plug.Target;
        var wasIn = into != null && plug.Weight > 0.99f && plug.Depth > 0.05f;

        a.KeepOut = b;
        var deepest = float.MinValue;
        for (var k = 0; k < 120; k++)
        {
            world.Frame();
            if (plug.OutWeight > 0.98f)
            {
                foreach (var point in ChainOf(plugBody))
                    deepest = MathF.Max(deepest, InsideTrunk(body, point));
            }
        }

        var chain = ChainOf(plugBody);
        var line = LineOf(plug);
        var off = 0f;
        for (var i = 2; i < chain.Length; i++)
            off = MathF.Max(off, OffLine(line, chain[i]));

        var frame = FrameOf(body);
        var front = float.MaxValue;
        var rises = true;
        for (var i = 1; i < line.Length; i++)
        {
            front = MathF.Min(front, Vector3.Dot(line[i] - frame.Hips, frame.Front));
            rises &= Vector3.Dot(line[i] - line[i - 1], frame.Up) > 0f;
        }

        t.Check($"outside, face to face: it lies over the front (side {plug.OutSide}), over the mons and up the belly ({front * 100f:F1} cm before the hips at the least, always toward the chest), {plug.OutAlong * 100f:F1} cm of it along the body, its bones at most {off * 1000f:F1} mm from the line and never under the skin ({deepest * 1000f:F1} mm)",
            wasIn && plug.Target == null && ReferenceEquals(plug.OutOf, into) && plug.OutSide == 1 && plug.OutWeight > 0.98f && front > 0.03f && rises && plug.OutAlong > 0.06f && off < 0.012f && deepest < 0.004f);

        var open = Spread(body, "iv_inshin_l", "iv_inshin_r");
        t.Check($"outside, face to face: the body it lies on is not opened as by a plug that is in ({open * 1000f:F2} mm wider than at rest), and the plug is shown at full thickness",
            MathF.Abs(open) < 0.002f && !plug.ThinnedNow);
    }

    /// <summary> How far each written bone that lies along the body (this far and more past where the plug meets it) is from a real skin, least and most, measured within the frame. </summary>
    private static (float Least, float Most) OffSkin(World world, FakeCharacter plugBody, PlugState plug, TouchSkin measure, PoseEditor of, long stamp, float past)
    {
        var (least, most) = (float.MaxValue, float.MinValue);
        world.AfterStep = () =>
        {
            if (!measure.Begin(of, stamp))
                return;

            var chain = ChainOf(plugBody);
            var toTip = 0f;
            for (var i = chain.Length - 1; i >= 1 && toTip <= plug.OutAlong - past; i--)
            {
                var off = measure.Distance(chain[i], out _, TouchSkin.SkipArms);
                (least, most) = (MathF.Min(least, off), MathF.Max(most, off));
                toTip += Vector3.Distance(chain[i], chain[i - 1]);
            }
        };
        world.Frame();
        world.AfterStep = null;
        return (least, most);
    }

    /// <summary> Bodies whose real skin is known: thinner and fatter than the bones guess. The plug lies on that skin either way. </summary>
    private static void ByTheRealSkin(T t)
    {
        var said = new List<string>();
        var ok = true;
        foreach (var (trunk, butt) in new[] { (0.75f, 0f), (1f, 0f), (0.8f, 0.05f) })
        {
            var (world, a, b, plugBody, body) = BentScene(60f);
            using var ownedPlug = plugBody;
            using var ownedBody = body;
            var plug = a.Plugs[0];
            a.KeepOut = b;
            world.Run(90);
            var (bonesLeast, bonesMost) = (0f, 0f);
            WholeSkin? skin = null;
            world.BeforeStep = () => skin ??= RealSkinTests.BodySkin(world.Editors[1], trunk, butt);
            world.Frame();
            world.BeforeStep = null;
            var measure = new TouchSkin(skin!);
            // The fattest has its opening 26 mm under the made-up skin: the plug comes out from under it, so it is measured from 5 cm on
            // and may still lie a little deep there.
            var (past, deep) = trunk >= 1f ? (0.05f, 0.01f) : (0.02f, 0.003f);
            (bonesLeast, bonesMost) = OffSkin(world, plugBody, plug, measure, world.Editors[1], 1, past);
            var byBones = plug.OutOnSkin;

            b.Surface = new BodySurface { WholeSkin = skin };
            world.Run(60);
            var before = ChainOf(plugBody);
            var (jump, least, most) = (0f, float.MaxValue, float.MinValue);
            for (var k = 0; k < 180; k++)
            {
                var stroke = 0.5f - 0.5f * MathF.Cos(k / 60f * 2f * MathF.PI * 2f);
                body.Place(BehindAt(0.04f + 0.05f * stroke), 0f, 1f);
                var (lo, hi) = OffSkin(world, plugBody, plug, measure, world.Editors[1], 2 + k, past);
                (least, most) = (MathF.Min(least, lo), MathF.Max(most, hi));
                var now = ChainOf(plugBody);
                for (var i = 0; i < now.Length; i++)
                    jump = MathF.Max(jump, Vector3.Distance(now[i], before[i]) * 60f);

                before = now;
            }

            // A shaft nobody measured counts as 18 mm thick from its line (Stroke.ShaftRadiusUsual), and lies 3 mm off the skin.
            var thick = LinkEngine.ShaftRadiusUsual + 0.003f;
            var fine = !byBones && plug.OutOnSkin && least > thick - deep && most < thick + 0.003f && jump < 1.5f && plug.Target == null;
            ok &= fine;
            said.Add($"trunk {trunk:F2}{(butt > 0f ? " with buttocks" : string.Empty)}: by its bones alone {bonesLeast * 1000f:F0} to {bonesMost * 1000f:F0} mm off that skin, by the skin {least * 1000f:F1} to {most * 1000f:F1} mm through every stroke, {jump:F2} m/s at the most{(fine ? string.Empty : " (WRONG)")}");
        }

        t.Check($"outside, real skin: where a body's real skin is known the plug lies on it, about as far off as it is thick, whatever the bones would guess, and never hovers; on a body whose opening is far under its skin it may lie up to 1 cm deep where it comes out ({string.Join("; ", said)})", ok);
    }

    /// <summary> A body with a longer, thicker penis that points up at an angle, as a standing one does. </summary>
    private static FakeCharacter StandingPlug(float degrees, float spacing, float girth)
    {
        var body = PlugBody(Vector3.Zero, 0f, girth);
        var pivot = new Vector3(0f, 0.85f, 0.05f);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -degrees * MathF.PI / 180f);
        var i = 0;
        foreach (var bone in body.Partials[0].Bones)
        {
            if (!bone.Name.StartsWith("iv_ochinko_", StringComparison.Ordinal))
                continue;

            bone.Pos = pivot + Vector3.Transform(new Vector3(0f, 0f, spacing * i++), turn);
            bone.Rot = Quaternion.Normalize(turn * bone.Rot);
        }

        body.ResetPose();
        return body;
    }

    /// <summary> Two stand face to face, the plug kept out, through a whole climax while the other body sways against it: apart, and pressed so
    /// close that the plug's root is under the other's skin. The plug lies still on that body: no bone whips round, no bend comes and goes. </summary>
    private static void SteadyThroughAClimax(T t)
    {
        var said = new List<string>();
        var ok = true;
        foreach (var (name, skinned, gap) in new[] { ("apart, by the bones", false, 0.10f), ("apart", true, 0.10f), ("far apart", true, 0.14f), ("pressed close", true, 0.06f) })
        {
            foreach (var fps in new[] { 30f, 60f, 144f })
            {
                var dt = 1f / fps;
                using var plugBody = StandingPlug(35f, 0.04f, 1.8f);
                using var body = Body(new Vector3(0f, 0.08f, 0.05f + gap), 180f);
                var (world, a, b) = Scene(plugBody, body);
                world.Run((int)(2f * fps), dt);
                var plug = a.Plugs[0];
                a.KeepOut = b;
                if (skinned)
                {
                    WholeSkin? skin = null;
                    world.BeforeStep = () => skin ??= RealSkinTests.BodySkin(world.Editors[1], 0.8f, 0f, 0.08f, 0.12f);
                    world.Frame(dt);
                    world.BeforeStep = null;
                    b.Surface = new BodySurface { WholeSkin = skin };
                }

                world.Run((int)(2f * fps), dt);
                var start = 0f;
                while (Climax.At(start, 1f).Pulse < 0 && start < 20f)
                    start += 0.05f;
                start -= 0.3f;

                var before = ChainOf(plugBody);
                var bendsBefore = new float[before.Length];
                var alongBefore = plug.OutAlong;
                var (turns, bendChanges, slides, least) = (0f, 0f, 0f, float.MaxValue);
                var frames = (int)(7f * fps);
                for (var k = 0; k < frames; k++)
                {
                    var now = Climax.At(start + k * dt, 1f);
                    a.Climax = ClimaxBody.From(now, true);
                    b.Climax = ClimaxBody.From(now, false);
                    body.Place(new Vector3(0f, 0.08f + 0.02f * MathF.Sin(k * dt * 2.3f), 0.05f + gap + 0.015f * MathF.Sin(k * dt * 3.1f)), 180f, 1f);
                    world.Frame(dt);
                    var chain = ChainOf(plugBody);
                    var bends = new float[chain.Length];
                    for (var i = 1; i < chain.Length; i++)
                    {
                        var lies = Vector3.Normalize(chain[i] - chain[i - 1]);
                        var lay = Vector3.Normalize(before[i] - before[i - 1]);
                        if (i >= 2)
                            bends[i] = MathF.Acos(Math.Clamp(Vector3.Dot(lies, Vector3.Normalize(chain[i - 1] - chain[i - 2])), -1f, 1f)) * 180f / MathF.PI;
                        if (k == 0)
                            continue;

                        turns = MathF.Max(turns, MathF.Acos(Math.Clamp(Vector3.Dot(lies, lay), -1f, 1f)) * 180f / MathF.PI / dt);
                        bendChanges = MathF.Max(bendChanges, MathF.Abs(bends[i] - bendsBefore[i]) / dt);
                    }

                    if (k > 0)
                        slides = MathF.Max(slides, MathF.Abs(plug.OutAlong - alongBefore) / dt);
                    least = MathF.Min(least, plug.OutAlong);
                    (before, bendsBefore, alongBefore) = (chain, bends, plug.OutAlong);
                }

                var fine = plug.OutSolved && plug.OutOnSkin == skinned && plug.OutWeight > 0.95f && least > 0.08f && turns < TurnMost && bendChanges < BendMost && slides < SlideMost;
                ok &= fine;
                said.Add($"{name} at {fps:F0} fps: turns {turns:F0} deg/s, bends change {bendChanges:F0} deg/s, slides {slides:F2} m/s, {least * 1000f:F0} mm on it at the least{(fine ? string.Empty : " (WRONG)")}");
            }
        }

        t.Check($"outside, through a climax: kept out while the other sways against it, the plug lies still on that body, apart and pressed close: no bone turns faster than {TurnMost:F0} deg/s, no bend changes faster than {BendMost:F0} deg/s, and what lies on the body never slides faster than {SlideMost:F1} m/s ({string.Join("; ", said)})", ok);
    }

    /// <summary> How fast a bone of a plug lying on a swaying body may turn, a bend between two change, and what lies on the body slide. It follows the skin
    /// down where it would else stand off it (the crease under a bust), so what lies on it goes with the sway a little more; a whip goes far past this. </summary>
    private const float TurnMost = 300f, BendMost = 450f, SlideMost = 0.8f;

    private static void StrokesSlideIt(T t)
    {
        var worst = new List<string>();
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            var dt = 1f / fps;
            var (world, a, b, plugBody, body) = BentScene(fps);
            using var ownedPlug = plugBody;
            using var ownedBody = body;
            var plug = a.Plugs[0];
            a.KeepOut = b;
            world.Run((int)(1.5f * fps), dt);

            // The animation's strokes go on as if it were in: the body goes 5 cm away and comes back, twice a second.
            var (least, most, jump, kept) = (float.MaxValue, 0f, 0f, true);
            var still = MathF.Max(a.Sensitive, b.Sensitive);
            var before = ChainOf(plugBody);
            var deepest = float.MinValue;
            for (var k = 0; k < (int)(3f * fps); k++)
            {
                var stroke = 0.5f - 0.5f * MathF.Cos(k * dt * 2f * MathF.PI * 2f);
                body.Place(BehindAt(0.04f + 0.05f * stroke), 0f, 1f);
                world.Frame(dt);
                var now = ChainOf(plugBody);
                for (var i = 0; i < now.Length; i++)
                {
                    jump = MathF.Max(jump, Vector3.Distance(now[i], before[i]) / dt);
                    deepest = MathF.Max(deepest, InsideTrunk(body, now[i]));
                }

                before = now;
                (least, most) = (MathF.Min(least, plug.OutAlong), MathF.Max(most, plug.OutAlong));
                kept &= plug.Target == null && plug.OutWeight > 0.9f && plug.OutSide == -1;
            }

            // Both feel it rub, and nothing of it while it lay still.
            var feel = still < 0.02f && b.Sensitive > 0.25f && a.Sensitive > 0.15f && b.React.Touched;
            if (!kept || !feel || most - least < 0.03f || jump > 2.5f || deepest > 0.004f)
                worst.Add($"{fps:F0} fps: {(kept ? "kept out" : "not kept out")}, {least * 100f:F1} to {most * 100f:F1} cm along, {jump:F2} m/s, {deepest * 1000f:F1} mm under the skin, felt {still:F2} still, {a.Sensitive:F2} and {b.Sensitive:F2} rubbing, reacts {b.React.Touched}");
            else if (fps == 60f)
                worst.Insert(0, $"at 60 fps {least * 100f:F1} to {most * 100f:F1} cm along, {jump:F2} m/s at the most");
        }

        t.Check($"outside, strokes: with the animation going on as if it were in, it slides along the body with each stroke, both feel it and it never goes in, at 30, 60 and 144 fps ({string.Join("; ", worst)})",
            worst.Count == 1 && worst[0].StartsWith("at 60", StringComparison.Ordinal));
    }

    private static void BackInAgain(T t)
    {
        var (world, a, b, plugBody, body) = BentScene(60f);
        using var ownedPlug = plugBody;
        using var ownedBody = body;
        var plug = a.Plugs[0];
        var (vagina, anus) = (b.Sockets[0], b.Sockets[1]);
        a.KeepOut = b;
        world.Run(90);
        var menu = LinkEngine.SocketsFor(a, b);

        a.KeepOut = null;
        var back = float.NaN;
        for (var k = 0; k < 240 && float.IsNaN(back); k++)
        {
            world.Frame();
            if (ReferenceEquals(plug.Target, vagina) && plug.Weight > 0.98f)
                back = (k + 1) / 60f;
        }

        world.Run(60);
        t.Check($"outside, the menu: lying outside it says so, with both sockets still in reach and the side it lies on (side {menu.Side}); let back in, the plug is in the vagina again {back:F2} s later and nothing of the lie is left",
            menu is { In: SocketPick.Outside, VaginaInReach: true, AnusInReach: true, Shows: true, Side: -1, Mouth: false, Finishes: true }
            && back < 1.5f && plug.OutWeight == 0f && plug.OutOf == null && !plug.OutSolved && plug.Depth > 0.05f);

        a.KeepOut = b;
        world.Run(90);
        (a.Pick, a.PickIn, a.KeepOut) = (SocketPick.Anus, b, null);
        var over = float.NaN;
        var detour = false;
        for (var k = 0; k < 240 && float.IsNaN(over); k++)
        {
            world.Frame();
            detour |= ReferenceEquals(plug.Target, vagina) && plug.Weight > 0.3f;
            if (ReferenceEquals(plug.Target, anus) && plug.Weight > 0.98f)
                over = (k + 1) / 60f;
        }

        t.Check($"outside, the menu: from outside the anus picked: it goes into the anus ({over:F2} s), not by way of the vagina", over < 2.5f && !detour);
    }

    private static void CountsAsWith(T t)
    {
        var (world, a, b, plugBody, body) = BentScene(60f);
        using var ownedPlug = plugBody;
        using var ownedBody = body;
        var plug = a.Plugs[0];
        var inLink = LinkEngine.IntimateLinkOf(a);
        a.KeepOut = b;
        var gap = 0;
        for (var k = 0; k < 120; k++)
        {
            world.Frame();
            if (!LinkEngine.IntimateLinkOf(a).In || !LinkEngine.IntimateLinkOf(b).In)
                gap++;
        }

        var (mine, theirs) = (LinkEngine.IntimateLinkOf(a), LinkEngine.IntimateLinkOf(b));
        t.Check($"outside, intimate mode: lying along the body counts as with it, either way round, so the mode stays on and the roles stay as they were ({gap} frames between in and outside with neither)",
            inLink is { In: true, Gives: true, Outside: false } && mine is { In: true, Gives: true, Outside: true, Depth: 0f } && ReferenceEquals(mine.Partner, b)
            && theirs is { In: true, Gives: false, Outside: true } && ReferenceEquals(theirs.Partner, a) && gap <= 12 && ReferenceEquals(LinkEngine.OutsideOf(a), plug));

        body.Place(BehindAt(0.9f), 0f, 1f);
        world.Run(120);
        t.Check("outside, intimate mode: the body gone out of reach, nothing lies along anything and nothing counts as with it",
            plug.OutOf == null && plug.OutWeight == 0f && !LinkEngine.IntimateLinkOf(a).In && !LinkEngine.IntimateLinkOf(b).In && LinkEngine.OutsideOf(a) == null);

        world.Reactions = false;
        body.Place(BehindAt(0.04f), 0f, 1f);
        world.Run(120);
        t.Check("outside, intimate mode: with bodies not reacting by themselves it still lies outside, and as with a plug that is in, neither end counts for the mode",
            plug.OutWeight > 0.98f && !LinkEngine.IntimateLinkOf(a).In && !LinkEngine.IntimateLinkOf(b).In);
    }

    private static void OutsideNeverWithoutAdult(T t)
    {
        var (world, a, b, plugBody, body) = BentScene(60f);
        using var ownedPlug = plugBody;
        using var ownedBody = body;
        var plug = a.Plugs[0];
        a.KeepOut = b;
        world.Run(90);
        var lay = plug.OutWeight > 0.98f;
        world.Engine.AllowAdult = false;
        world.Run(120);
        var untouched = plugBody.PoseIsUntouched(out var first);
        t.Check($"outside: with adult content off nothing lies along anything and the plug is as the animation has it ({(untouched ? "untouched" : first)})",
            lay && plug.OutWeight == 0f && plug.OutOf == null && untouched && !LinkEngine.IntimateLinkOf(a).In);

        world.Engine.AllowAdult = true;
        b.NoAdult = true;
        world.Run(120);
        t.Check("outside: a body that takes no part in adult content has nothing lie along it", plug.OutWeight == 0f && plug.OutOf == null && plugBody.PoseIsUntouched(out _));
    }

    /// <summary> One of the two is drawn as a body that takes no part from one frame to the next: in that very frame nothing is in it or along it any more, and it is as the animation has it. </summary>
    private static void NotForOneFrame(T t)
    {
        var said = new List<string>();
        foreach (var (lies, its) in new[] { (false, false), (false, true), (true, false), (true, true) })
        {
            var (world, a, b, plugBody, body) = BentScene(60f);
            using var ownedPlug = plugBody;
            using var ownedBody = body;
            var plug = a.Plugs[0];
            a.KeepOut = lies ? b : null;
            world.Run(90);
            var was = lies ? plug.OutWeight : plug.Weight;
            (its ? a : b).NoAdult = true;
            world.Frame();

            // Against the hips: those of the one that still takes part may be on their way back from a stroke.
            Vector3 Against(Xform bone, Xform hips) => Vector3.Transform(bone.Pos - hips.Pos, Quaternion.Conjugate(hips.Rot));
            var (now, rest) = (plugBody.Now("j_kosi"), plugBody.Rest("j_kosi"));
            var off = plug.Names.Max(name => Vector3.Distance(Against(plugBody.Now(name), now), Against(new Xform(plugBody.Rest(name).Pos, plugBody.Rest(name).Rot, Vector3.One), new Xform(rest.Pos, rest.Rot, Vector3.One))));
            var small = (its ? plugBody : body).PoseIsUntouched(out var first);
            if (!(was > 0.98f) || off > 1e-5f || !small || plug.Weight > 0f || plug.OutWeight > 0f)
                said.Add($"{(lies ? "along it" : "in it")}, {(its ? "the one whose it is" : "the other")}: {off * 1000f:F1} mm off{(small ? string.Empty : $", {first}")}");
        }

        t.Check($"outside: a body that takes no part from now on has nothing in it or along it from that very frame on, and its own is as the animation has it ({(said.Count == 0 ? "either way round" : string.Join("; ", said))})", said.Count == 0);
    }

    private static void AimedAtAPlace(T t)
    {
        var (world, a, b, plugBody, body) = BentScene(60f);
        using var ownedPlug = plugBody;
        using var ownedBody = body;
        (a.KeepOut, a.KeepOutAim) = (b, FinishAim.Back);
        world.Run(90);

        // Asked where the cum code asks: inside the frame, while the poses can be read.
        var (back, belly, ahead, at) = (false, false, false, Vector3.Zero);
        world.AfterStep = () =>
        {
            back = LinkEngine.AimOf(a, out at);
            a.KeepOutAim = FinishAim.Belly;
            belly = LinkEngine.AimOf(a, out _);
            a.KeepOutAim = FinishAim.Auto;
            ahead = LinkEngine.AimOf(a, out _);
            a.KeepOutAim = FinishAim.Back;
        };
        world.Frame();
        world.AfterStep = null;
        var onBack = InsideTrunk(body, at);
        t.Check($"outside, the aim: from behind, the back is a place on the skin of the back ({-onBack * 1000f:F0} mm off a trunk 8 cm deep); the belly is out of reach and straight ahead is no place, so those shots fly as the tip points",
            back && MathF.Abs(onBack) < 0.03f && !belly && !ahead);

        var tip = ChainOf(plugBody)[^1];
        var speed = 3f;
        var way = Cum.CumSim.AimAt(tip, at, speed, Vector3.UnitZ);
        var (p, v, hit) = (tip, way * speed, float.MaxValue);
        for (var k = 0; k < 2000; k++)
        {
            v += new Vector3(0f, -9.81f, 0f) * 0.0005f;
            p += v * 0.0005f;
            hit = MathF.Min(hit, Vector3.Distance(p, at));
        }

        var far = Cum.CumSim.AimAt(tip, tip + new Vector3(0f, 0f, 50f), speed, Vector3.UnitY);
        t.Check($"outside, the aim: a shot sent that way passes {hit * 1000f:F0} mm from the place; for a place too far for its speed it goes as far as it can ({MathF.Asin(far.Y) * 180f / MathF.PI:F0} degrees up)",
            hit < 0.01f && MathF.Abs(MathF.Asin(far.Y) * 180f / MathF.PI - 45f) < 1f && MathF.Abs(way.Length() - 1f) < 1e-4f);
    }
}
