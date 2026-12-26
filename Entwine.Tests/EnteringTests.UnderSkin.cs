using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> What is in a body is made as thin and kept as short as the real skin round it asks, and no more than that. </summary>
internal static partial class EnteringTests
{
    /// <summary> The body of a scene gets a skin all over, which runs steeply in to the opening of the scene's socket as a real body's does; or loses it. </summary>
    private static unsafe void SkinFor(InsideScene scene, bool on)
    {
        var member = scene.World.Members[1];
        if (!on)
        {
            member.Surface = null;
            return;
        }

        scene.Body.ResetPose();
        var editor = new PoseEditor(9, 9);
        editor.Begin(scene.Body.Skel);
        var skin = RealSkinTests.BodySkin(editor);
        var points = new List<(string Bone, Vector3 At, Vector3 Out)>();
        var (open, into) = (editor.ToModel(scene.Opening), Vector3.Normalize(editor.DirectionToModel(scene.Into)));
        for (var v = 0; v < skin.Count; v++)
        {
            var bone = skin.Bones[skin.BoneOf[v * WholeSkin.Influences]];
            var (off, turn) = (skin.RestAt[v] - open, editor.TryGet(editor.Find(bone), out var x) ? x.Rot : Quaternion.Identity);
            if (Vector3.Dot(off, into) > 0f || (off - into * Vector3.Dot(off, into)).Length() > 0.02f)
                points.Add((bone, skin.RestAt[v], Vector3.Transform(skin.LocalNormal[v * WholeSkin.Influences], turn)));
        }

        const float deep = 0.05f, wide = 0.015f;
        var side = Vector3.Normalize(Vector3.Cross(into, MathF.Abs(into.X) < 0.9f ? Vector3.UnitX : Vector3.UnitZ));
        for (var ring = 0; ring <= 5; ring++)
        {
            for (var k = 0; k < 6; k++)
            {
                var away = Vector3.Transform(side, Quaternion.CreateFromAxisAngle(into, k * MathF.Tau / 6f));
                points.Add(("j_kosi", open - into * (deep * ring / 5f) + away * (0.003f + wide * ring / 5f), Vector3.Normalize(-away * deep - into * wide)));
            }
        }

        member.Surface = new BodySurface { WholeSkin = RealSkinTests.Make(editor, points) };
        editor.End();
    }

    /// <summary> How far a point lies from the nearest point of a body's skin, as the body is posed now, in metres. </summary>
    private static float FromSkin(FakeCharacter body, WholeSkin skin, Vector3 at, long stamp)
    {
        var least = float.MaxValue;
        for (var v = 0; v < skin.Count; v++)
        {
            var (sum, total) = (Vector3.Zero, 0f);
            for (var k = v * WholeSkin.Influences; k < (v + 1) * WholeSkin.Influences; k++)
            {
                if (!(skin.Weight[k] > 0f))
                    continue;

                var bone = body.Now(skin.Bones[skin.BoneOf[k]], 0);
                sum += body.World(bone.Pos + Vector3.Transform(skin.Local[k] * bone.Scale, bone.Rot)) * skin.Weight[k];
                total += skin.Weight[k];
            }

            least = MathF.Min(least, Vector3.Distance(sum / total, at));
        }

        return least;
    }

    private static void UnderSkin(T t)
    {
        // Slow strokes, all of it in a body with far more room than it needs.
        foreach (var (socket, size) in new[] { (InsideSocket.Anus, 1f), (InsideSocket.Vagina, 1f), (InsideSocket.Anus, 0.8f) })
        {
            using var scene = new InsideScene(new InsideCase(socket, InsidePose.Standing, size, 0.17f, 6, 0.036f, 0f, 0f));
            SkinFor(scene, true);
            scene.Put(0.10f);
            scene.World.Run(60);
            var (jump, shorts, thinDeep, deep, least, seen) = (0f, 0f, 1f, 0, 1f, 0);
            var (was, shortWas) = (Array.Empty<float>(), 1f);
            for (var k = 0; k < 240; k++)
            {
                scene.Put(0.05f + 0.05f * MathF.Cos(k * MathF.Tau / 120f));
                scene.World.Frame();
                if (!scene.In)
                    continue;

                var plug = scene.Plug;
                var now = Enumerable.Range(0, plug.Count).Select(i => plug.ThinnedNow ? plug.Thinned[i] : 1f).ToArray();
                if (was.Length > 0)
                    (jump, shorts) = (MathF.Max(jump, now.Zip(was, (a, b) => MathF.Abs(a - b)).Max()), MathF.Max(shorts, MathF.Abs(plug.Short - shortWas)));
                (was, shortWas, least, seen) = (now, plug.Short, MathF.Min(least, plug.Short), seen + 1);
                if (k % 20 != 0)
                    continue;

                for (var i = 1; i < plug.Count; i++)
                {
                    if (Enumerable.Range(0, 5).Min(s => FromSkin(scene.Body, scene.World.Members[1].Surface!.WholeSkin!, Vector3.Lerp(plug.ChainWorld[i], plug.ChainWorld[i + 1], s / 4f), k)) < 0.05f * size)
                        continue;

                    (thinDeep, deep) = (MathF.Min(thinDeep, now[i]), deep + 1);
                }
            }

            t.Check($"under the skin, {SocketName(socket)}, size {size:0.0}: where the skin is 5 cm and more away on every side it is left {thinDeep * 100f:F0} % as thick at the least ({deep} looks), and {least * 100f:F0} % as long; in slow strokes a bone's thickness changes by {jump * 100f:F0} % in a frame at the most, its length by {shorts * 100f:F1} %",
                seen > 200 && deep > 5 && thinDeep > 0.8f && jump < 0.25f && shorts < 0.02f);
        }

        SkinComesLater(t);
        RoomByTheSkin(t);
        SkinAsItStands(t);
    }

    /// <summary> How thick each bone of a plug is left, of its own thickness, as it is shown now. </summary>
    private static float[] LeftThick(PlugState plug) => Enumerable.Range(0, plug.Count).Select(i => plug.ThinnedNow ? plug.Thinned[i] : 1f).ToArray();

    /// <summary> A body's skin is read, or lost, or the body is made anew, while something is in it. </summary>
    private static void SkinComesLater(T t)
    {
        foreach (var fps in new[] { 200f, 60f, 20f })
        {
            using var scene = new InsideScene(new InsideCase(InsideSocket.Anus, InsidePose.Standing, 1f, 0.17f, 6, 0.036f, 0f, 0f));
            var (world, plug, taker) = (scene.World, scene.Plug, scene.World.Members[1]);
            world.Reactions = false;
            void For(float seconds, Action each)
            {
                for (var k = 0; k < seconds * fps; k++)
                {
                    world.Frame(1f / fps);
                    each();
                }
            }

            (float Jump, float[] End) Watch(float seconds)
            {
                var (jump, was) = (0f, LeftThick(plug));
                For(seconds, () =>
                {
                    var now = LeftThick(plug);
                    (jump, was) = (MathF.Max(jump, now.Zip(was, (a, b) => MathF.Abs(a - b)).Max()), now);
                });
                return (jump, was);
            }

            scene.Put(0.10f);
            For(1f, () => { });
            scene.Put(0.062f);
            For(1f, () => { });
            var before = LeftThick(plug);
            SkinFor(scene, true);
            var come = Watch(1f);
            world.Away.Add(scene.Body);
            var away = Watch(0.2f);
            world.Away.Clear();
            var back = Watch(0.5f);
            var skin = taker.Surface;
            taker.Surface = null;
            var gone = Watch(1f);
            var most = MathF.Max(0.05f, 4f / fps);
            t.Check($"under the skin, {fps:F0} fps: a skin that is read while it is in makes it thinner over a moment ({come.Jump * 100f:F0} % in a frame at the most, to {come.End.Min() * 100f:F0} % at its thinnest from {before.Min() * 100f:F0} %), and one that is lost no longer over a moment too ({gone.Jump * 100f:F0} %, to {gone.End.Min() * 100f:F0} %)",
                scene.In && skin != null && before.Min() > 0.99f && come.End.Min() < 0.7f && come.Jump < most && gone.End.Min() > 0.99f && gone.Jump < most);
            t.Check($"under the skin, {fps:F0} fps: while the body is made anew what is in it stays as thick as it was ({away.Jump * 100f:F0} % in a frame at the most, {back.Jump * 100f:F0} % once it is there again)", away.Jump < 0.05f && back.Jump < 0.05f);
        }
    }

    /// <summary> How deep there is room in a body: no less than ever where its skin was not read, and once it is read down to the deepest there is over a moment. </summary>
    private static void RoomByTheSkin(T t)
    {
        foreach (var fps in new[] { 60f, 20f })
        {
            (InsideScene Scene, Func<float> Deep) Made(bool limits)
            {
                var scene = new InsideScene(new InsideCase(InsideSocket.Anus, InsidePose.Standing, 1f, 0.32f, 6, 0.036f, 0f, 0f));
                (scene.World.Engine.SkinInside, scene.World.Reactions) = (limits, false);
                scene.Put(0.10f);
                Run(scene, 1f, () => { });
                scene.Put(0.02f);
                Run(scene, 1.5f, () => { });
                return (scene, () => scene.Plug.Solver.Room);
            }

            void Run(InsideScene scene, float seconds, Action each)
            {
                for (var k = 0; k < seconds * fps; k++)
                {
                    scene.World.Frame(1f / fps);
                    each();
                }
            }

            var (plain, plainDeep) = Made(false);
            var (scene, deep) = Made(true);
            using var _ = plain;
            using var __ = scene;
            var (without, unread) = (plainDeep(), deep());
            SkinFor(scene, true);
            var (jump, was) = (0f, unread);
            Run(scene, 1.5f, () => (jump, was) = (MathF.Max(jump, MathF.Abs(deep() - was)), deep()));
            t.Check($"under the skin, {fps:F0} fps: a body whose skin was not read has as much room as ever ({unread * 100f:F1} cm of it, without limits {without * 100f:F1}); read while it is in, it ends sooner over a moment ({was * 100f:F1} cm, {jump * 1000f:F0} mm in a frame at the most)",
                scene.In && without > 0.19f && MathF.Abs(unread - without) < 1e-4f && was < 0.165f && jump < 1.3f / fps);
        }
    }

    /// <summary> Two who hug, one with something in the mouth: the skin of the neck counts where the lean of the hug has it, not where the animation has it. </summary>
    private static void SkinAsItStands(T t)
    {
        using var scene = new InsideScene(new InsideCase(InsideSocket.MouthMade, InsidePose.Standing, 1f, 0.17f, 6, 0.036f, 0f, 0f));
        SkinFor(scene, true);
        var (world, plug, taker) = (scene.World, scene.Plug, scene.World.Members[1]);
        (world.HandsEnabled, world.Reactions) = (true, false);
        foreach (var member in world.Members)
            member.Setup.Hugs = true;
        var measure = new TouchSkin(taker.Surface!.WholeSkin!);
        var (off, leaned, seen, stamp) = (0f, 0f, 0, 1L << 40);
        world.AfterStep = () =>
        {
            if (!scene.In || taker.Editor is not { Ready: true } body || plug.Owner.Editor is not { Ready: true } editor || !measure.Begin(body, ++stamp))
                return;

            leaned = MathF.Max(leaned, taker.HugWeight * Vector3.Distance(scene.Body.WorldNow("j_kao", 0), scene.Body.World(scene.Body.Rest("j_kao").Pos)));
            for (var i = 1; i + 1 < plug.Count; i++)
            {
                if (!float.IsFinite(plug.UnderSkin[i]) || !float.IsFinite(plug.UnderSkin[i - 1]))
                    continue;

                var least = float.MaxValue;
                for (var s = 0; s <= 2; s++)
                    least = MathF.Min(least, measure.Under(editor.ToWorld(Vector3.Lerp(plug.Solver.Bones[i].Pos, plug.Solver.Bones[i + 1].Pos, s / 2f)), TouchSkin.SkipArms | TouchSkin.SkipHead));
                (off, seen) = (MathF.Max(off, MathF.Abs(least - plug.UnderSkin[i])), seen + 1);
            }
        };
        scene.Body.Place(new Vector3(0f, 0f, 0.34f), 180f, 1f);
        for (var k = 0; k < 240; k++)
        {
            var open = scene.Socket.WorldPos;
            PoseInsidePlug(scene.PlugBody, open - scene.Into * 0.05f, scene.Into, scene.Spacing, scene.Girth);
            world.Frame();
        }

        t.Check($"under the skin: in a mouth whose head a hug has leaned {leaned * 100f:F1} cm the skin is asked where it stands then ({off * 1000f:F1} mm off at the most, {seen} looks)", leaned > 0.02f && seen > 50 && off < 0.001f);
    }
}
