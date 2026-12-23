using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> How much of the shaft by its root the replay leaves out where it says how far past its root the shaft keeps off the skin, in metres:
    /// the root is where the animation has it, and may be in the other's hair as it is. </summary>
    private const float ShaftPast = 0.05f;

    /// <summary> Nearer than this the shaft's own skin is in the other's, in metres: a usual shaft's thickness from its middle line. </summary>
    private const float ShaftThickWarn = 0.015f;

    /// <summary> "outside-saved FOLDER [seconds=8] [every=4] [aim=face]": a saved scene played with the penis kept out of the other body, as Outside and Pull out have it.
    /// Frame by frame: which opening it lies beside, how much of the lie shows, whether the lie held, where it meets the line, and how deep the shaft goes into the other
    /// body (a few round shapes about its bones), against how deep the animation alone has it. No name is printed. </summary>
    /// <summary> Where a made-up body stands in the world now, as its skeleton has it. </summary>
    private static unsafe Xform RootNowOf(FakeCharacter body)
    {
        var t = body.Skel->Transform;
        return new Xform(new Vector3(t.Position.X, t.Position.Y, t.Position.Z), new Quaternion(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W), new Vector3(t.Scale.X, t.Scale.Y, t.Scale.Z));
    }

    public static void OutsideOnSaved(string folder, float seconds, int every, FinishAim aim, string? draw = null)
    {
        using var stage = new SavedTogether(folder);
        var giverAt = stage.All.FindIndex(one => one.Member.Setup.Plugs?.Any(p => p is { Enabled: true, Template: PartTemplates.Plug }) == true);
        var takerAt = giverAt < 0 ? -1 : stage.All.FindIndex(one => !ReferenceEquals(one.Member, stage.All[giverAt].Member));
        Console.WriteLine(FormattableString.Invariant($"== {Path.GetFileName(folder.TrimEnd('\\', '/'))}: {seconds:F0} s at 60 fps, kept out (aim {aim}) =="));
        if (giverAt < 0 || takerAt < 0)
        {
            Console.WriteLine("  nobody with a penis plug and somebody else: nothing to keep out");
            return;
        }

        var (giver, taker) = (stage.All[giverAt].Member, stage.All[takerAt].Member);
        var (giverFake, takerFake) = (stage.All[giverAt].Fake, stage.All[takerAt].Fake);
        (giver.KeepOut, giver.KeepOutAim) = (taker, aim);

        // The hands the scene shows on a thing go back on it, so a body bowed over to them is as it was in the game.
        var onThings = ThingsSeen(folder);
        stage.PutOnThings(onThings);
        Console.WriteLine($"  {onThings.Count} hand(s) put back on a thing, as the scene shows them");

        const float dt = 1f / 60f;
        stage.Step(dt);
        stage.ReadSkins();
        var plug = giver.Plugs.FirstOrDefault(p => p.Setup.Enabled && p.Setup.Template == PartTemplates.Plug);
        if (plug == null || plug.Count < 2)
        {
            Console.WriteLine("  the penis plug is not on the body here");
            return;
        }

        // The tip, past the last bone as far as the plug's tip reaches; and how much the shaft bends: the angles between each two of its pieces, added up, in degrees.
        var (last, before) = (plug.Names[plug.Count - 1], plug.Names[plug.Count - 2]);
        Vector3 Tip(Func<string, Vector3> at) => at(last) + (at(last) - at(before)) * MathF.Max(plug.Setup.TipLength, 0f);
        float Bend(Func<string, Vector3> at)
        {
            var bend = 0f;
            for (var i = 1; i + 1 < plug.Count; i++)
            {
                var (from, to) = (at(plug.Names[i]) - at(plug.Names[i - 1]), at(plug.Names[i + 1]) - at(plug.Names[i]));
                if (from.LengthSquared() > 1e-12f && to.LengthSquared() > 1e-12f)
                    bend += MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(from), Vector3.Normalize(to)), -1f, 1f)) * 180f / MathF.PI;
            }

            return bend;
        }

        // The shaft's deepest point in the other body: its bones, four places between each two, and the tip past the last.
        float Deepest(Func<string, Vector3> at, InsideVolume volume, out string where)
        {
            (var deepest, where) = (float.MaxValue, string.Empty);
            var n = plug.Count;
            if (n < 2)
                return 0f;

            var points = new Vector3[n + 1];
            for (var i = 0; i < n; i++)
                points[i] = at(plug.Names[i]);
            points[n] = points[n - 1] + (points[n - 1] - points[n - 2]) * MathF.Max(plug.Setup.TipLength, 0f);
            for (var i = 0; i < n; i++)
            {
                for (var s = 0; s < 4; s++)
                {
                    var p = Vector3.Lerp(points[i], points[i + 1], s / 4f);
                    var outside = volume.Outside(p);
                    if (outside < deepest)
                        (deepest, where) = (outside, s == 0 ? plug.Names[i] : FormattableString.Invariant($"{plug.Names[i]}+{s}/4"));
                }
            }

            var end = volume.Outside(points[n]);
            if (end < deepest)
                (deepest, where) = (end, "tip");
            return deepest;
        }

        // The shaft against the other's real skin, measured while the bones are open: how near its middle line comes to that skin (below zero: inside it), as this
        // replay has the shaft and as the game had it. The arms are left out: a hand by the face is no face.
        TouchSkin? measure = null;
        long stamp = 0;
        var (ownSkin, gameSkin, gameNoHead, gameBare, ownBare, ownPast, ownNoHair) = (float.NaN, float.NaN, float.NaN, float.NaN, float.NaN, float.NaN, float.NaN);
        var (gameWhere, bareWhere, ownWhere, ownNoHairWhere) = (string.Empty, string.Empty, string.Empty, string.Empty);
        var (ownAir, gameAir) = (float.NaN, float.NaN);

        // The same skin without the hair and what is worn on the head: so a shaft in the hair is told from one in the face.
        var bareBody = stage.All[takerAt].Body;
        var bareJob = new SurfaceJob { Kind = bareBody.Kind, Bind = BindOf(bareBody), WholeSkin = true };
        foreach (var seenModel in bareBody.Models.Where(m => !new[] { "_hir", "_met" }.Any(word => (m.GamePath.Length > 0 ? m.GamePath : m.Path).Contains(word, StringComparison.OrdinalIgnoreCase))))
            bareJob.Models.Add(new SurfaceJob.ModelSeen(seenModel.Copy != null ? Path.Combine(stage.Scene.Folder, seenModel.Copy) : seenModel.Path, seenModel.GamePath.Length > 0 ? seenModel.GamePath : seenModel.Path, seenModel.Attributes));
        var table = bareBody.Table != null && File.Exists(bareBody.Table) ? bareBody.Table : Path.Combine(stage.Scene.Folder, "human.pbd");
        var bareSkin = SurfaceWork.Run(bareJob, path => (File.Exists(path) ? MdlGeometry.Parse(File.ReadAllBytes(path), out _) : null, "the file is not there"),
            File.Exists(table) ? RaceDeform.Parse(File.ReadAllBytes(table), out _) : null, new List<string>())?.WholeSkin is { } bareWhole ? new TouchSkin(bareWhole) : null;

        float NearestSkin(Vector3[] bones, int skip, out string where, float past = 0f) => NearestOn(measure!, bones, skip, out where, past);
        float NearestOn(TouchSkin skin, Vector3[] bones, int skip, out string where, float past = 0f)
        {
            (var nearest, where) = (float.MaxValue, string.Empty);
            var tip = bones[^1] + (bones[^1] - bones[^2]) * MathF.Max(plug.Setup.TipLength, 0f);
            var gone = 0f;
            for (var i = 0; i <= bones.Length; i++)
            {
                var (from, to) = i < bones.Length ? (bones[i], i + 1 < bones.Length ? bones[i + 1] : tip) : (tip, tip);
                for (var s = 0; s < (i < bones.Length ? 4 : 1); s++)
                {
                    // Only from so far along the shaft on.
                    if (gone + Vector3.Distance(from, to) * s / 4f < past)
                        continue;

                    var d = skin.Distance(Vector3.Lerp(from, to, s / 4f), out _, skip);
                    if (d < nearest)
                        (nearest, where) = (d, FormattableString.Invariant($"{(gone + Vector3.Distance(from, to) * s / 4f) * 100f:F0} cm from the base"));
                }

                gone += Vector3.Distance(from, to);
            }

            return nearest;
        }

        // How much air there is under the shaft where it is over the other body: past its first 5 cm, the places within 10 cm of the skin (hair left out), how far
        // its middle line is from the skin there on average. Lying on the body that is about as thick as it is; curving away, much more.
        float Air(Vector3[] bones)
        {
            var (sum, count) = (0f, 0);
            var tip = bones[^1] + (bones[^1] - bones[^2]) * MathF.Max(plug.Setup.TipLength, 0f);
            var gone = 0f;
            for (var i = 0; i < bones.Length; i++)
            {
                var (from, to) = (bones[i], i + 1 < bones.Length ? bones[i + 1] : tip);
                for (var s = 0; s < 4; s++)
                {
                    if (gone + Vector3.Distance(from, to) * s / 4f < ShaftPast)
                        continue;

                    var d = measure!.Distance(Vector3.Lerp(from, to, s / 4f), out _, TouchSkin.SkipArms | TouchSkin.SkipHair);
                    if (float.IsFinite(d) && d < 0.1f)
                        (sum, count) = (sum + d, count + 1);
                }

                gone += Vector3.Distance(from, to);
            }

            return count > 0 ? sum / count : float.NaN;
        }

        // How thick the shaft is from its middle line, in metres, as the plug takes it: so the air under it is told from its own thickness.
        var radius = float.NaN;
        // Along the shaft, every 2.5 cm from its root to its tip: how much air there is under its own skin (+) or how deep that is in the other's (-), by the real
        // skin, the head left out; "far" with no skin near. So where it bridges a dip and where its tip goes under shows.
        var profile = string.Empty;
        string Profile(Vector3[] bones)
        {
            var tip = bones[^1] + (bones[^1] - bones[^2]) * MathF.Max(plug.Setup.TipLength, 0f);
            var chain = bones.Append(tip).ToArray();
            var (said, next, gone) = (new List<string>(), 0f, 0f);
            for (var i = 0; i + 1 < chain.Length; i++)
            {
                var length = Vector3.Distance(chain[i], chain[i + 1]);
                for (; next <= gone + length + 1e-4f; next += 0.025f)
                {
                    var p = Vector3.Lerp(chain[i], chain[i + 1], Math.Clamp((next - gone) / MathF.Max(length, 1e-6f), 0f, 1f));
                    var d = measure!.Distance(p, out _, TouchSkin.SkipArms | TouchSkin.SkipHead);
                    said.Add(float.IsFinite(d) ? FormattableString.Invariant($"{(d - radius) * 100f:+0.0;-0.0}") : "far");
                }

                gone += length;
            }

            return string.Join(" ", said);
        }

        stage.World.AfterStep = () =>
        {
            if (float.IsNaN(radius) && giver.Editor is { } giverOwn && plug.Count >= 2)
            {
                var model = (float)typeof(LinkEngine).GetMethod("SkinRadius", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [plug])!;
                var thick = plug.Rest.Take(plug.Count).Max(b => MathF.Max(MathF.Min(MathF.Abs(b.Scale.X), MathF.Abs(b.Scale.Y)), MathF.Min(MathF.Max(MathF.Abs(b.Scale.X), MathF.Abs(b.Scale.Y)), MathF.Abs(b.Scale.Z))));
                radius = model * giverOwn.WorldPerModel * thick;
            }

            (ownSkin, gameSkin, gameNoHead, gameBare, ownBare, ownPast, ownNoHair) = (float.NaN, float.NaN, float.NaN, float.NaN, float.NaN, float.NaN, float.NaN);
            if (plug.Count < 2 || taker.Surface?.WholeSkin is not { } whole || taker.Editor is not { Ready: true } takerEditor || giver.Editor is not { } giverEditor)
                return;

            measure ??= new TouchSkin(whole);
            if (!measure.Begin(takerEditor, ++stamp))
                return;

            var own = new Vector3[plug.Count];
            for (var i = 0; i < plug.Count; i++)
                own[i] = giverEditor.TryGet(plug.Chain[i], out var bone) ? giverEditor.ToWorld(bone.Pos) : giverFake.WorldNow(plug.Names[i]);
            ownSkin = NearestSkin(own, TouchSkin.SkipArms, out ownWhere);
            ownPast = NearestSkin(own, TouchSkin.SkipArms, out _, ShaftPast);
            ownNoHair = NearestSkin(own, TouchSkin.SkipArms | TouchSkin.SkipHair, out ownNoHairWhere, ShaftPast);
            (ownAir, gameAir) = (Air(own), Air(plug.Names.Take(plug.Count).Select(name => stage.SeenAt(giverAt, name)).ToArray()));
            profile = float.IsFinite(radius)
                ? FormattableString.Invariant($"this replay {Profile(own)} | the game {Profile(plug.Names.Take(plug.Count).Select(name => stage.SeenAt(giverAt, name)).ToArray())}")
                : string.Empty;
            var seen = plug.Names.Take(plug.Count).Select(name => stage.SeenAt(giverAt, name)).ToArray();
            gameSkin = NearestSkin(seen, TouchSkin.SkipArms, out gameWhere);
            gameNoHead = NearestSkin(seen, TouchSkin.SkipArms | TouchSkin.SkipHead, out _);
            if (bareSkin != null && bareSkin.Begin(takerEditor, stamp))
            {
                gameBare = NearestOn(bareSkin, seen, TouchSkin.SkipArms, out bareWhere);
                ownBare = NearestOn(bareSkin, own, TouchSkin.SkipArms, out _, ShaftPast);
            }
        };

        // With "draw=INTO": the two from the side at every printed frame, as the game showed them (left) and as this build has them (right); above whole, below the
        // opening from near. Hair, hats and tails are left out, so the shaft shows against the skin.
        var drawnAt = new[] { takerAt, giverAt };
        var drawnModels = draw == null ? null : drawnAt.Select(b => KissModels(stage.Scene, stage.All[b].Body)).ToArray();
        var (toEye, right, above, whole, wholeScale, pictures) = (Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero, 0f, 0);
        (Xform Root, Xform[] Bones) GameNow(int b)
        {
            var (from, to, share) = stage.Now;
            if (from == null || to == null || !from.Present[b] || !to.Present[b])
                return (RootNowOf(stage.All[b].Fake), NowOf(stage.All[b].Fake, stage.All[b].Body));

            var bones = new Xform[from.After[b].Length];
            for (var i = 0; i < bones.Length; i++)
                bones[i] = Mix(from.After[b][i], to.After[b][i], share);
            var root = Mix(from.Root[b], to.Root[b], share);
            return (new Xform(root.Pos + stage.Shift[b], root.Rot, root.Scale), bones);
        }

        void Picture()
        {
            // Once it has come out: the first moments are the way out of the opening.
            if (drawnModels == null || draw == null || stage.Clock < 0.5f)
                return;

            const int cell = 380, top = 14;
            if (wholeScale == 0f)
            {
                var hips = drawnAt.Select(b => stage.All[b].Fake.WorldNow("j_kosi", 0)).ToArray();
                var way = hips[1] - hips[0];
                way.Y = 0f;
                way = way.LengthSquared() > 1e-8f ? Vector3.Normalize(way) : Vector3.UnitZ;
                toEye = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, way));

                // From the side the tip is on, so a shaft beside a head is not behind it.
                var tipAt = stage.All[giverAt].Fake.WorldNow(plug.Names[plug.Count - 1], 0);
                var head = stage.All[takerAt].Fake.WorldNow(plug.OutStraight ? "j_kao" : "j_kosi", 0);
                if (Vector3.Dot(tipAt - head, toEye) < 0f)
                    toEye = -toEye;
                right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, toEye));
                above = Vector3.Cross(toEye, right);
                var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
                foreach (var b in drawnAt)
                {
                    foreach (var bone in stage.All[b].Fake.Partials[0].Bones)
                    {
                        var at = stage.All[b].Fake.WorldNow(bone.Name, 0);
                        var seen = new Vector2(Vector3.Dot(at, right), Vector3.Dot(at, above));
                        (low, high) = (Vector2.Min(low, seen), Vector2.Max(high, seen));
                    }
                }

                whole = right * ((low.X + high.X) * 0.5f) + above * ((low.Y + high.Y) * 0.5f);
                wholeScale = (cell - 24) / MathF.Max(MathF.Max(high.X - low.X, high.Y - low.Y) * 1.12f, 0.5f);
            }

            var focus = plug.OutOf?.WorldPos ?? stage.All[takerAt].Fake.WorldNow("j_kosi", 0);
            var close = right * Vector3.Dot(focus, right) + above * Vector3.Dot(focus, above);
            var closeScale = cell / 0.55f;
            var (width, height) = (2 * cell, 2 * (cell + top));
            var rgb = new byte[width * height * 3];
            for (var i = 0; i < rgb.Length; i += 3)
                (rgb[i], rgb[i + 1], rgb[i + 2]) = (24, 24, 28);
            var depth = new float[width * height];
            Array.Fill(depth, float.NegativeInfinity);
            Vector3[] tones = [new(236f, 190f, 170f), new(150f, 160f, 215f)];
            for (var side = 0; side < 2; side++)
            {
                for (var n = 0; n < drawnAt.Length; n++)
                {
                    var b = drawnAt[n];
                    var (root, bones) = side == 0 ? GameNow(b) : (RootNowOf(stage.All[b].Fake), NowOf(stage.All[b].Fake, stage.All[b].Body));
                    var scratch = new Matrix4x4[bones.Length];
                    foreach (var model in drawnModels[n])
                    {
                        var at = Skinned(model, stage.All[b].Body, root, bones, scratch);
                        PaintMesh(at, model.Corners, tones[n], side * cell, top, cell, whole, wholeScale, right, above, toEye, rgb, null, 0, depth, width);
                        PaintMesh(at, model.Corners, tones[n], side * cell, cell + 2 * top, cell, close, closeScale, right, above, toEye, rgb, null, 0, depth, width);
                    }
                }
            }

            for (var y = 0; y < height; y++)
            {
                var o = (y * width + cell) * 3;
                (rgb[o], rgb[o + 1], rgb[o + 2]) = (70, 70, 78);
            }

            HandPicture.Text(rgb, width, 8, 3, "IN THE GAME", (230, 230, 230));
            HandPicture.Text(rgb, width, cell + 8, 3, FormattableString.Invariant($"THIS BUILD  {stage.Clock:F1} S"), (230, 230, 230));
            HandPicture.Text(rgb, width, 8, cell + top + 3, "FROM NEAR", (170, 170, 170));
            Directory.CreateDirectory(draw);
            File.WriteAllBytes(Path.Combine(draw, $"outside-{Path.GetFileName(folder.TrimEnd('\\', '/'))}-{pictures++:000}.png"), HandPicture.Png(width, height, rgb));
        }

        var frames = (int)(seconds / dt);
        var rows = new List<(float T, string Beside, float Weight, bool Held, bool OnSkin, float In, float AnimIn)>();
        var skins = new List<(float Own, float Game, float Bare, float OwnBare, float OwnPast, float OwnNoHair)>();
        var airs = new List<(float Own, float Game)>();
        var speeds = new List<(float Own, float Anim, float T)>();
        var bends = new List<(float Own, float Game, float Anim, float T)>();
        Vector3? ownTipWas = null, animTipWas = null;
        for (var k = 0; k < frames; k++)
        {
            stage.Step(dt);
            if (!plug.Found || taker.Editor is not { } editor)
            {
                (ownTipWas, animTipWas) = (null, null);
                continue;
            }

            // How fast the tip goes in this replay, frame by frame, against the animation's own in it; and the bends while the lie shows.
            var (ownTipNow, animTipNow) = (Tip(name => giverFake.WorldNow(name)), Tip(name => SceneKit.Animated(giverFake, name)));
            if (ownTipWas is { } ownWas && animTipWas is { } animWas)
                speeds.Add((Vector3.Distance(ownTipNow, ownWas) / dt, Vector3.Distance(animTipNow, animWas) / dt, stage.Clock));
            (ownTipWas, animTipWas) = (ownTipNow, animTipNow);
            var bendNow = (Own: Bend(name => giverFake.WorldNow(name)), Game: Bend(name => stage.SeenAt(giverAt, name)), Anim: Bend(name => SceneKit.Animated(giverFake, name)), T: stage.Clock);
            if (plug.OutWeight >= 0.5f)
                bends.Add(bendNow);

            var volume = new InsideVolume(takerFake, editor.WorldPerModel);
            var inside = -Deepest(name => giverFake.WorldNow(name), volume, out var where);
            var animInside = -Deepest(name => SceneKit.Animated(giverFake, name), volume, out _);
            var beside = plug.OutOf?.Setup.Name ?? "-";
            rows.Add((stage.Clock, beside, plug.OutWeight, plug.OutSolved, plug.OutOnSkin, inside, animInside));
            if (float.IsFinite(ownSkin) && float.IsFinite(gameSkin))
                skins.Add((ownSkin, gameSkin, gameBare, ownBare, ownPast, ownNoHair));
            if (plug.OutWeight >= 0.5f && float.IsFinite(ownAir) && float.IsFinite(gameAir))
                airs.Add((ownAir, gameAir));
            if (k % Math.Max(every, 1) != 0)
                continue;

            Picture();

            Console.WriteLine(FormattableString.Invariant($"           the shaft's middle line nearest the real skin: the game {gameSkin * 100f,5:F1} cm ({gameWhere}; {gameNoHead * 100f,5:F1} with the head left out; {gameBare * 100f,5:F1} without the hair, {bareWhere}), this replay {ownSkin * 100f,5:F1} ({ownWhere}; past its first {ShaftPast * 100f:F0} cm without the hair and hats {ownBare * 100f,5:F1}; past its first {ShaftPast * 100f:F0} cm with the hair's own model left out {ownNoHair * 100f,5:F1}, {ownNoHairWhere}; below zero: inside it)"));

            var mouth = taker.Sockets.FirstOrDefault(s => s.Setup.Template == PartTemplates.Mouth);
            var baseOff = mouth is { Found: true } ? Vector3.Distance(giverFake.World(plug.Rest[0].Pos), mouth.WorldPos) : float.NaN;
            var baseBeside = plug.OutOf is { Found: true } opening ? Vector3.Distance(giverFake.World(plug.Rest[0].Pos), opening.WorldPos) : float.NaN;

            // The tip as the game left it when the scene was saved, and as this replay has it: each against where the animation has it, and how far from the mouth.
            var (animTip, gameTip, ownTip) = (animTipNow, Tip(name => stage.SeenAt(giverAt, name)), ownTipNow);

            // How near the shaft passes the mouth (the socket, just behind the lips), and how far along the shaft that is: so a shaft that goes through the lips shows.
            (float Near, float Along) Passes(Func<string, Vector3> at)
            {
                if (mouth is not { Found: true })
                    return (float.NaN, float.NaN);

                var (near, along, gone) = (float.MaxValue, 0f, 0f);
                var previous = at(plug.Names[0]);
                for (var i = 0; i <= plug.Count; i++)
                {
                    var point = i < plug.Count ? at(plug.Names[i]) : Tip(at);
                    for (var s = 1; s <= 8 && i > 0; s++)
                    {
                        var p = Vector3.Lerp(previous, point, s / 8f);
                        var d = Vector3.Distance(p, mouth.WorldPos);
                        if (d < near)
                            (near, along) = (d, gone + Vector3.Distance(previous, point) * s / 8f);
                    }

                    gone += i > 0 ? Vector3.Distance(previous, point) : 0f;
                    previous = point;
                }

                return (near, along);
            }

            var (gamePass, ownPass) = (Passes(name => stage.SeenAt(giverAt, name)), Passes(name => giverFake.WorldNow(name)));
            Console.WriteLine(FormattableString.Invariant($"           the shaft's nearest to the mouth: the game {gamePass.Near * 100f,5:F1} cm, {gamePass.Along * 100f,5:F1} cm from its base; this replay {ownPass.Near * 100f,5:F1} cm, {ownPass.Along * 100f,5:F1} cm from its base"));
            Console.WriteLine(FormattableString.Invariant($"           the tip off the animation: the game {Vector3.Distance(gameTip, animTip) * 100f,5:F1} cm, this replay {Vector3.Distance(ownTip, animTip) * 100f,5:F1}; ")
                              + FormattableString.Invariant($"from the mouth: the game {(mouth is { Found: true } ? Vector3.Distance(gameTip, mouth.WorldPos) * 100f : float.NaN),5:F1} cm, this replay {(mouth is { Found: true } ? Vector3.Distance(ownTip, mouth.WorldPos) * 100f : float.NaN),5:F1}, the animation {(mouth is { Found: true } ? Vector3.Distance(animTip, mouth.WorldPos) * 100f : float.NaN),5:F1}"));
            Console.WriteLine(FormattableString.Invariant($"  {stage.Clock,6:F3} s: beside {beside,-6} lie {plug.OutWeight:F2} {(plug.OutSolved ? "held" : "NOT held")}{(plug.OutOnSkin ? ", on the skin" : ", by the bones")}, cheek {plug.OutCheek,2}, ")
                              + FormattableString.Invariant($"meets {plug.OutJoin * 100f,5:F1} cm along, lies {plug.OutLies * 100f,5:F1}; in a socket: {plug.Target?.Setup.Name ?? "-"} ({plug.Weight:F2}); ")
                              + FormattableString.Invariant($"the base {baseOff * 100f,5:F1} cm from the mouth and {baseBeside * 100f,5:F1} from the opening it is beside; the shaft {inside * 100f,5:F1} cm into the body at its deepest ({where}), the animation {animInside * 100f,5:F1}"));
            Console.WriteLine(FormattableString.Invariant($"           air (+) or in (-) under its skin every 2.5 cm from its root, in cm: {profile}"));
            Console.WriteLine(FormattableString.Invariant($"           the shaft bends {bendNow.Own,5:F1} deg in this replay ({(plug.OutStraight ? FormattableString.Invariant($"straight, turned {plug.OutSwing * 180f / MathF.PI:F1} deg at its base") : "laid along the line")}), the game {bendNow.Game,5:F1}, the animation {bendNow.Anim,5:F1}"));
        }

        // How the tip moved from one saved frame to the next in the game, against how it moves by the animation alone: a jump shows as a step far above the animation's.
        var savedBody = stage.All[giverAt].Body;
        if (plug.Count >= 2 && plug.Names.Take(plug.Count).All(savedBody.At.ContainsKey))
        {
            Vector3 SavedTip(SavedFrame f, Xform[] bones)
            {
                Vector3 At(string name) => Vector3.Transform(bones[savedBody.At[name]].Pos, MatrixOf(f.Root[giverAt]));
                var (lastBone, beforeBone) = (At(plug.Names[plug.Count - 1]), At(plug.Names[plug.Count - 2]));
                return lastBone + (lastBone - beforeBone) * MathF.Max(plug.Setup.TipLength, 0f);
            }

            var steps = new List<(int K, float Game, float Anim)>();
            for (var k = 1; k < stage.Scene.Frames.Count; k++)
            {
                var (was, now) = (stage.Scene.Frames[k - 1], stage.Scene.Frames[k]);
                if (!was.Present[giverAt] || !now.Present[giverAt] || !(now.Dt > 1e-4f))
                    continue;

                steps.Add((k, Vector3.Distance(SavedTip(now, now.After[giverAt]), SavedTip(was, was.After[giverAt])) / now.Dt,
                    Vector3.Distance(SavedTip(now, now.Before[giverAt]), SavedTip(was, was.Before[giverAt])) / now.Dt));
            }

            if (steps.Count > 0)
            {
                var sorted = steps.OrderByDescending(s => s.Game).ToList();
                Console.WriteLine(FormattableString.Invariant($"  the tip from one saved frame to the next, in the game: {steps.Average(s => s.Game) * 100f:F0} cm a second on average, {sorted[0].Game * 100f:F0} at the most (frame {sorted[0].K}); ")
                                  + FormattableString.Invariant($"by the animation alone {steps.Average(s => s.Anim) * 100f:F0} and {steps.Max(s => s.Anim) * 100f:F0}; the five fastest in the game: {string.Join(", ", sorted.Take(5).Select(s => FormattableString.Invariant($"frame {s.K} {s.Game * 100f:F0} (animation {s.Anim * 100f:F0})")))}"));
            }
        }

        if (speeds.Count > 0)
        {
            var sortedOwn = speeds.OrderByDescending(s => s.Own).ToList();
            Console.WriteLine(FormattableString.Invariant($"  the tip in this replay: {speeds.Average(s => s.Own) * 100f:F0} cm a second on average, {sortedOwn[0].Own * 100f:F0} at the most (at {sortedOwn[0].T:F2} s; ")
                              + FormattableString.Invariant($"{sortedOwn[Math.Min(sortedOwn.Count - 1, sortedOwn.Count / 100)].Own * 100f:F0} at the 99th percentile); by the animation alone in it {speeds.Average(s => s.Anim) * 100f:F0} and {speeds.Max(s => s.Anim) * 100f:F0}; ")
                              + FormattableString.Invariant($"faster than 60 at {string.Join(", ", speeds.Where(s => s.Own > 0.6f).Select(s => s.T.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).Take(12))}"));
            var settled = speeds.Where(s => s.T >= 1f).ToList();
            if (settled.Count > 0)
                Console.WriteLine(FormattableString.Invariant($"  from 1 s on, once it has come out: the tip {settled.Average(s => s.Own) * 100f:F0} cm a second on average, {settled.Max(s => s.Own) * 100f:F0} at the most; the animation {settled.Average(s => s.Anim) * 100f:F0} and {settled.Max(s => s.Anim) * 100f:F0}"));
        }

        if (bends.Count > 0)
        {
            var most = bends.MaxBy(b => b.Own);
            Console.WriteLine(FormattableString.Invariant($"  the shaft's bend while the lie shows, {bends.Count} frames: this replay {bends.Average(b => b.Own):F1} deg on average, {most.Own:F1} at the most (at {most.T:F2} s); ")
                              + FormattableString.Invariant($"the game {bends.Average(b => b.Game):F1} and {bends.Max(b => b.Game):F1}; the animation {bends.Average(b => b.Anim):F1} and {bends.Max(b => b.Anim):F1}; ")
                              + FormattableString.Invariant($"over 30 deg at {string.Join(", ", bends.Where(b => b.Own > 30f).Select(b => b.T.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).Take(12))}"));
        }

        if (airs.Count > 0)
            Console.WriteLine(FormattableString.Invariant($"  air under the shaft where it is over the body, past its first {ShaftPast * 100f:F0} cm ({airs.Count} frames with the lie showing): its middle line ")
                              + FormattableString.Invariant($"{airs.Average(a => a.Own) * 100f:F1} cm off the skin on average in this replay, {airs.Max(a => a.Own) * 100f:F1} at the most; the game {airs.Average(a => a.Game) * 100f:F1} and {airs.Max(a => a.Game) * 100f:F1}; ")
                              + FormattableString.Invariant($"the shaft is {radius * 100f:F1} cm thick from its middle line, so under its own skin that is {(airs.Average(a => a.Own) - radius) * 100f:F1} cm of air in this replay and {(airs.Average(a => a.Game) - radius) * 100f:F1} in the game"));

        if (rows.Count == 0)
            return;

        var shown = rows.Count(r => r.Weight >= 0.5f);
        var dropped = rows.Count(r => !r.Held);
        var none = rows.Count(r => r.Beside == "-");
        var deep = rows.Count(r => r.In > 0.01f);
        var deepShown = rows.Count(r => r.In > 0.01f && r.Weight >= 0.5f);
        var (worst, worstAnim) = (rows.Max(r => r.In), rows.Max(r => r.AnimIn));
        var flips = 0;
        for (var i = 1; i < rows.Count; i++)
            flips += (rows[i].Weight >= 0.5f) != (rows[i - 1].Weight >= 0.5f) ? 1 : 0;
        Console.WriteLine(FormattableString.Invariant($"  {rows.Count} frames: the lie shows half or more in {shown} ({100f * shown / rows.Count:F0} %), goes from more than half to less or back {flips} times; ")
                          + FormattableString.Invariant($"not held in {dropped}, beside no opening in {none}; the shaft more than 1 cm into the body in {deep} ({deepShown} of them with the lie showing), ")
                          + FormattableString.Invariant($"{worst * 100f:F1} cm at the deepest, the animation alone {worstAnim * 100f:F1}"));
        if (skins.Count > 0)
            Console.WriteLine(FormattableString.Invariant($"  by the real skin, {skins.Count} frames: the shaft's middle line comes {skins.Min(s => s.Game) * 100f:F1} cm from it at the nearest in the game, ")
                              + FormattableString.Invariant($"inside it in {skins.Count(s => s.Game < 0f)} frames and within 3 cm in {skins.Count(s => s.Game < 0.03f)}; this replay {skins.Min(s => s.Own) * 100f:F1} cm, ")
                              + FormattableString.Invariant($"inside in {skins.Count(s => s.Own < 0f)} and within 3 cm in {skins.Count(s => s.Own < 0.03f)}; ")
                              + FormattableString.Invariant($"without the hair, in the game {skins.Where(s => float.IsFinite(s.Bare)).Select(s => s.Bare).DefaultIfEmpty(float.NaN).Min() * 100f:F1} cm at the nearest, inside in {skins.Count(s => s.Bare < 0f)}; ")
                              + FormattableString.Invariant($"this replay past its first {ShaftPast * 100f:F0} cm {skins.Where(s => float.IsFinite(s.OwnBare)).Select(s => s.OwnBare).DefaultIfEmpty(float.NaN).Min() * 100f:F1} cm, inside in {skins.Count(s => s.OwnBare < 0f)} ")
                              + FormattableString.Invariant($"and nearer than the shaft is thick in {skins.Count(s => s.OwnBare < ShaftThickWarn)}; ")
                              + FormattableString.Invariant($"this replay past its first {ShaftPast * 100f:F0} cm, hair and all: {skins.Min(s => s.OwnPast) * 100f:F1} cm at the nearest, inside in {skins.Count(s => s.OwnPast < 0f)}; ")
                              + FormattableString.Invariant($"with the hair's own model left out: {skins.Min(s => s.OwnNoHair) * 100f:F1} cm at the nearest, inside in {skins.Count(s => s.OwnNoHair < 0f)}"));
    }
}
