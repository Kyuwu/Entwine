using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Companions;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> What came of the floating friend in one opening of a saved real body: the room its chain had there as the plug solver found it, how deep it went, how much of its part well inside the body
    /// shows from outside from the side it shows most from (0 to 1), how far any of it went under the skin outside the opening (a thigh, a buttock), how far the opening opened and
    /// the belly bulged, and in how many of the frames the step had it in. </summary>
    private sealed record Plugged(string What, float Room, float Deepest, float Shows, float Sunk, float Opened, float Bulged, float In, float Slope = 0f, float SlopeMost = 0f, float Head = 0f, float Up = 0f, float UpMost = 0f);

    /// <summary> "friend-saved FOLDER... [obj=PATH] [each=N] [seconds=S]": a toy of the user's own (or, without one, a plain one 20 cm long) in the vagina and the anus of every saved
    /// real body, in the animation it was saved in, at sizes and frame rates drawn by lot, stroked as in a round alone. No name is printed. </summary>
    internal static int FriendSaved(string[] args)
    {
        string? Said(string key) => args.FirstOrDefault(a => a.StartsWith(key + "=", StringComparison.Ordinal)) is { } a ? a[(key.Length + 1)..] : null;
        var each = Said("each") is { } n ? int.Parse(n) : 2;
        var seconds = Said("seconds") is { } s ? float.Parse(s, System.Globalization.CultureInfo.InvariantCulture) : 4f;
        var path = Said("obj") ?? @"E:\Entwine toys\dildo.obj";
        drawTo = Said("draw");
        mostIn = Said("most") is { } capped ? float.Parse(capped, System.Globalization.CultureInfo.InvariantCulture) : float.PositiveInfinity;
        shifted = Said("shift") is { } by ? float.Parse(by, System.Globalization.CultureInfo.InvariantCulture) : 0f;
        flipped = Said("roll") == "flip";
        var openings = (Said("sockets") ?? "vagina,anus").Split(',').Select(o => o.Trim().ToLowerInvariant() switch
        {
            "vagina" => FriendSocket.Vagina, "anus" => FriendSocket.Anus, "mouth" => FriendSocket.Mouth, _ => FriendSocket.None,
        }).Where(o => o != FriendSocket.None).ToArray();
        var (model, why) = ((OrbiterModel?)null, string.Empty);
        if (Said("model") is { } builtIn)
            (model, path) = (OrbiterModels.Of(builtIn), string.Empty);
        else if (File.Exists(path))
            model = OwnModels.Load(path, out why);
        if (File.Exists(path) && model == null)
        {
            Console.WriteLine($"the toy could not be read: {why}");
            return 1;
        }

        var fit = model?.Fit ?? new OrbiterFit(new Vector3(0f, 0.1f, 0f), Vector3.UnitY, 0.2f, 0.029f);

        // Its skin, every fourth point, in its own space with the bone it is on; a plain one is a tube of its thickness.
        var toy = model != null
            ? model.Build().Vertices.Where((_, i) => i % 4 == 0 || model.Made == null).Select(v => (v.At, v.Bone)).ToArray()
            : Enumerable.Range(0, 400).Select(i => new Vector3(fit.Radius * MathF.Cos(i * 0.7f), fit.Tip.Y - fit.Length * (i / 400f), fit.Radius * MathF.Sin(i * 0.7f)))
                .Select(p => (p, OrbiterModel.SliceOf(p, fit))).ToArray();
        Console.WriteLine(FormattableString.Invariant($"the toy: {(model != null ? model.Name : "a plain one")}, goes in {fit.Length * 100f:F1} cm, {fit.Radius * 200f:F1} cm thick, {toy.Length} points of its skin measured"));

        var all = new List<Plugged>();
        var none = 0;
        foreach (var folder in args.Where(Directory.Exists))
        {
            var scene = ReadScene(folder);
            var random = new Random(11);
            for (var who = 0; who < scene.Bodies.Count; who++)
            {
                if (scene.Bodies[who].NoAdult)
                    continue;

                for (var k = 0; k < each; k++)
                {
                    foreach (var which in openings)
                    {
                        if (FriendOnce(scene, folder, who, which, fit, toy, random, seconds, model) is { } one)
                            all.Add(one);
                        else
                            none++;
                    }
                }
            }
        }

        if (all.Count == 0)
        {
            Console.WriteLine($"nothing went in: no scenes, or no body with such an opening ({none} tried)");
            return 1;
        }

        static float At(IEnumerable<float> values, float share)
        {
            var sorted = values.OrderBy(v => v).ToArray();
            return sorted[(int)MathF.Round((sorted.Length - 1) * share)];
        }

        Console.WriteLine(FormattableString.Invariant($"{all.Count} openings with the toy in them, {none} not there or switched off"));
        foreach (var which in new[] { "vagina", "anus", "mouth" })
        {
            var these = all.Where(p => p.What.EndsWith(which, StringComparison.Ordinal)).ToArray();
            if (these.Length == 0)
                continue;

            Console.WriteLine(FormattableString.Invariant($"  {which}, {these.Length} times: room for {At(these.Select(p => p.Room), 0.5f) * 100f:F1} cm usually ({At(these.Select(p => p.Room), 0f) * 100f:F1} at the least), in to {At(these.Select(p => p.Deepest), 0.5f) * 100f:F1} cm, in for {these.Average(p => p.In):P0} of the frames"));
            Console.WriteLine(FormattableString.Invariant($"    of its part well inside, this much shows from outside: {At(these.Select(p => p.Shows), 0.5f):P1} usually, {At(these.Select(p => p.Shows), 1f):P1} at the most"));
            Console.WriteLine(FormattableString.Invariant($"    under the skin outside the opening: {At(these.Select(p => p.Sunk), 0.5f) * 100f:F1} cm usually, {At(these.Select(p => p.Sunk), 1f) * 100f:F1} at the most"));
            Console.WriteLine(FormattableString.Invariant($"    the opening opens {At(these.Select(p => p.Opened), 0.5f):F2}, the belly bulges {At(these.Select(p => p.Bulged), 0.5f):F2} (usually)"));
            if (which == "mouth")
            {
                Console.WriteLine(FormattableString.Invariant($"    it passes the lips {At(these.Select(p => p.Slope), 0.5f):F1} degrees off straight in usually, {these.Max(p => p.SlopeMost):F1} at the most; the head turns to meet it {At(these.Select(p => p.Head), 0.5f):F1} degrees usually, {these.Max(p => p.Head):F1} at the most"));
                Console.WriteLine(FormattableString.Invariant($"    and {At(these.Select(p => p.Up), 0.5f) * 1000f:F1} mm off where the mouth's way in has it usually, {these.Max(p => p.UpMost) * 1000f:F1} at the most (up or down, as the mouth face measures)"));
            }
        }

        foreach (var worst in all.OrderByDescending(p => p.Shows).Take(3).Concat(all.OrderByDescending(p => p.Sunk).Take(3)).Distinct())
            Console.WriteLine(FormattableString.Invariant($"    {worst.What}: room {worst.Room * 100f:F1} cm, in {worst.Deepest * 100f:F1}, shows {worst.Shows:P1}, under {worst.Sunk * 100f:F1}, opens {worst.Opened:F2}, bulges {worst.Bulged:F2}"));
        return 0;
    }

    /// <summary> How much of these points shows from outside a body, from the side they show most from: in front of the nearest of its skin, and of the toy's own part outside it,
    /// as seen from there, on a grid of about a centimetre (a cell and the ones round it, so gaps between the skin's points do not count). From eight sides square to the toy's line:
    /// the skin is taken within 40 cm of the opening, which covers the hips and thighs round it, but not the body above, so it is not looked at along the line. At a mouth, where
    /// the toy turns down the throat, from eight sides round the body as one looks at it ("line" its up), its whole skin in the way: from below, along the trunk, nothing shows. </summary>
    private static float ShowsFromOutside(WholeSkin skin, Vector3 near, Vector3 line, List<Vector3> points, List<Vector3> cover, float within = 0.4f)
    {
        if (points.Count == 0)
            return 0f;

        var around = Enumerable.Range(0, skin.Count).Where(v => Vector3.DistanceSquared(skin.Now[v], near) < within * within).Select(v => skin.Now[v]).Concat(cover).ToArray();
        var most = 0f;
        var nearest = new Dictionary<(int, int), float>();
        const float cell = 0.009f;
        var first = Vector3.Normalize(Vector3.Cross(line, MathF.Abs(line.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        for (var k = 0; k < 8; k++)
        {
            var toward = Vector3.Transform(first, Quaternion.CreateFromAxisAngle(line, MathF.Tau * k / 8f));
            var right = Vector3.Normalize(Vector3.Cross(toward, line));
            var up = Vector3.Cross(right, toward);
            nearest.Clear();
            foreach (var p in around)
            {
                var key = ((int)MathF.Floor(Vector3.Dot(p, right) / cell), (int)MathF.Floor(Vector3.Dot(p, up) / cell));
                var depth = Vector3.Dot(p, toward);
                nearest[key] = nearest.TryGetValue(key, out var was) ? MathF.Max(was, depth) : depth;
            }

            var shows = 0;
            foreach (var p in points)
            {
                var (x, y, depth) = ((int)MathF.Floor(Vector3.Dot(p, right) / cell), (int)MathF.Floor(Vector3.Dot(p, up) / cell), Vector3.Dot(p, toward));
                var skinAt = float.MinValue;
                for (var i = -1; i <= 1; i++)
                for (var j = -1; j <= 1; j++)
                {
                    if (nearest.TryGetValue((x + i, y + j), out var s))
                        skinAt = MathF.Max(skinAt, s);
                }

                shows += depth > skinAt + 0.004f ? 1 : 0;
            }

            most = MathF.Max(most, shows / (float)points.Count);
        }

        return most;
    }

    /// <summary> Where "friend-saved draw=FOLDER" writes, for each body and opening, the skin near the opening and the toy at its deepest: to draw a picture of. </summary>
    private static string? drawTo;

    /// <summary> "roll=flip": the toy turned the other way round on its line, its top to the back at the vagina and to the front at the anus. </summary>
    private static bool flipped;

    /// <summary> "most=M": its strokes go no further in than this, in metres. </summary>
    private static float mostIn = float.PositiveInfinity;

    /// <summary> "shift=S": its skin drawn this far toward its underside off its chain, in metres, as a shaft beside its line was: to see that the measures catch that. </summary>
    private static float shifted;

    private static Plugged? FriendOnce(SavedScene scene, string folder, int who, FriendSocket which, OrbiterFit fit, (Vector3 At, int Bone)[] toy, Random random, float seconds, OrbiterModel? model = null)
    {
        var body = scene.Bodies[who];
        var template = which switch { FriendSocket.Vagina => PartTemplates.Vagina, FriendSocket.Anus => PartTemplates.Anus, _ => PartTemplates.Mouth };
        var (plugs, sockets) = (body.Setup.Plugs, body.Setup.Sockets);
        if (sockets?.Any(s => s.Template == template && s.Enabled) != true)
            return null;

        using var stage = new SavedStage(scene, who, random);
        (body.Setup.Plugs, body.Setup.Sockets) = (plugs, sockets);
        stage.World.Reactions = true;
        var me = stage.Me;
        for (var k = 0; k < 20; k++)
            stage.Step([]);

        // Measured as the plugin measures in the game: its whole skin, and the edges of its openings.
        me.Surface = SkinAsInGame(scene, body, me);
        var skin = me.Surface?.WholeSkin is { } whole ? new TouchSkin(whole) : null;
        var socket = me.Sockets.FirstOrDefault(s => s.Setup.Template == template);
        if (socket == null || skin == null)
            return null;

        var (engine, stroke, friend) = (stage.World.Engine, new InAndOut(), me.Friend);
        var (room, deepest, through, sunk, opened, bulged, frames, inFrames) = (float.MaxValue, 0f, float.MinValue, float.MinValue, 0f, 0f, 0, 0);
        var (notReady, noSkin, measured, stroked) = (0, 0, 0, 0);
        var (throughDepth, sunkAt, sunkDepth) = (0f, 0f, 0f);
        var (slopes, headMost, ups) = (new List<float>(), 0f, new List<float>());
        var (drawn, clockNow) = (false, 0f);
        var (inside, outside) = (new List<Vector3>(), new List<Vector3>());
        var posed = new CumStandInPose();
        var deepestAsked = fit.Length;
        long stamp = 1L << 42;

        // Measured inside the step, while the pose is there: the toy as the friend's service lies it, its tip on the way in as deep as it is, its up along the way in, its underside
        // to the side the engine says; and bent, each slice of it, as the engine bent its chain (see OrbiterModel.Bend).
        stage.World.AfterStep = () =>
        {
            if (!stroke.Stroking || frames % 6 != 0 || !engine.FriendAnswered(me))
                return;
            if (me.Editor is not { Ready: true } editor)
            {
                notReady++;
                return;
            }

            if (!skin.Begin(editor, ++stamp))
            {
                noSkin++;
                return;
            }

            measured++;
            var turn = Flight.Lies(friend.Into, flipped ? -friend.Under : friend.Under);
            var tipAt = friend.Open + friend.Into * stroke.Depth;
            var bent = engine.FriendShaped(me);

            // A model as the service draws it: posed where it lies, bent as the engine bent its chain.
            var place = tipAt - Vector3.Transform(fit.Tip, turn);
            if (model != null)
            {
                if (model.Cums)
                    model.Pose(posed, place, turn, 1f, _ => 1f);
                else
                    model.Pose(posed, place, turn, 1f, 0f);
                if (bent)
                    model.Bend(posed, place, turn, 1f, friend);
            }

            Vector3 Placed((Vector3 At, int Bone) point)
            {
                if (model != null)
                    return posed.Bones[point.Bone].At + Vector3.Transform((point.At + Vector3.UnitZ * shifted) * posed.Bones[point.Bone].Size, posed.Bones[point.Bone].Turn);

                // A plain one: as thin as the solver left it there, round its line.
                var straight = tipAt + Vector3.Transform(point.At - fit.Tip, turn);
                if (!bent)
                    return straight;
                if (point.Bone is < 1 or > OrbiterModel.Slices)
                    return straight + friend.Bent[0] - friend.Straight[0];

                var k = point.Bone - 1;
                var off = point.At - (fit.Tip - fit.Way * (fit.Length * (1f - (float)k / OrbiterModel.Slices)));
                var along = fit.Way * Vector3.Dot(off, fit.Way);
                return friend.Bent[k] + Vector3.Transform(along + (off - along) * friend.Thinned[k], Quaternion.Normalize(friend.Turned[k] * turn));
            }

            if (drawTo != null && !drawn && stroke.Depth > 0.95f * deepestAsked && clockNow > 2f && me.Surface?.WholeSkin is { } wholeSkin && wholeSkin.Begin(editor))
            {
                drawn = true;
                wholeSkin.PoseAll();
                var near = Enumerable.Range(0, wholeSkin.Count).Where(v => Vector3.Distance(wholeSkin.Now[v], friend.Open) < 0.4f).ToArray();
                var frame = BodyFrame.Of(editor);
                var picture = new
                {
                    open = V(friend.Open), into = V(friend.Into), front = V(editor.DirectionToWorld(frame.Front)), side = V(editor.DirectionToWorld(frame.Side)), up = V(editor.DirectionToWorld(frame.Up)),
                    depth = stroke.Depth, room = friend.Plug?.Room ?? 0f,
                    skin = near.Select(v => V(wholeSkin.Now[v])).ToArray(), normals = near.Select(v => V(wholeSkin.NowNormal[v])).ToArray(),
                    toy = toy.Select(t => V(Placed(t))).ToArray(),
                    chain = friend.Bent.Select(V).Append(V(friend.Tip)).ToArray(), straight = friend.Straight.Select(V).ToArray(),
                    channel = Enumerable.Range(0, socket.ChannelCount).Select(i => V(socket.ChannelWorld[i])).ToArray(), socketAt = V(socket.WorldPos),
                    weight = friend.Shown,
                };
                Directory.CreateDirectory(drawTo);
                File.WriteAllText(Path.Combine(drawTo, $"{Path.GetFileName(folder.TrimEnd('\\', '/'))[9..]}-{who + 1}-{which}.json".ToLowerInvariant()), System.Text.Json.JsonSerializer.Serialize(picture));
                static float[] V(Vector3 v) => [v.X, v.Y, v.Z];
            }
            deepest = MathF.Max(deepest, friend.Plug is { Solved: true } plug ? plug.Depth : 0f);
            inside.Clear();
            outside.Clear();
            foreach (var point in toy)
            {
                var p = Placed(point);
                var along = Vector3.Dot(p - friend.Open, friend.Into);
                if (along > 0.04f)
                {
                    inside.Add(p);
                    continue;
                }

                if (along < 0f)
                    outside.Add(p);

                // Before the opening and away from it, it is not to be under the skin.
                var distance = skin.Distance(p, out _, TouchSkin.SkipArms);
                if (float.IsFinite(distance) && along < -ClipBefore && Vector3.Distance(p, friend.Open) > ClipAround && -distance > sunk)
                    (sunk, sunkAt, sunkDepth) = (-distance, along, stroke.Depth);
            }

            // Well in it is to be hidden in the body: how much of it shows from outside, from the side it shows most from.
            if (me.Surface?.WholeSkin is { } seen && seen.Begin(editor))
            {
                seen.PoseAll();
                var share = which == FriendSocket.Mouth
                    ? ShowsFromOutside(seen, friend.Open, editor.DirectionToWorld(BodyFrame.Of(editor).Up), inside, outside, float.PositiveInfinity)
                    : ShowsFromOutside(seen, friend.Open, friend.Into, inside, outside);
                if (share > through)
                    (through, throughDepth) = (share, stroke.Depth);
            }
        };

        var clock = 0f;
        while (clock < seconds)
        {
            (friend.Asked, friend.Socket, friend.Most, friend.Radius, friend.Depth, friend.Seated) = (true, which, fit.Length, fit.Radius, stroke.Depth, true);
            frames++;
            var dt = stage.Step([]);
            clock += dt;
            clockNow = clock;
            if (!engine.FriendAnswered(me))
                continue;

            if (friend.Plug is { Solved: true, Room: > 0f } solvedIn)
                room = MathF.Min(room, solvedIn.Room);
            deepestAsked = MathF.Min(fit.Length, mostIn);
            stroke.Step(true, deepestAsked, 1f, dt);
            stroked += stroke.Stroking ? 1 : 0;
            inFrames += engine.FriendIn(me, out _, out _, out _) ? 1 : 0;
            (opened, bulged) = (MathF.Max(opened, socket.Enter.Open), MathF.Max(bulged, socket.Enter.Bulge));

            // At a mouth: how far off straight in it passes the lips, as the mouth measures it, and how far the head turns to meet it, in degrees.
            if (which == FriendSocket.Mouth && stroke.Stroking && socket.Enter.Plug is { Friend: true } && socket.Enter.Depth > 0.02f)
            {
                slopes.Add(MathF.Abs(MathF.Asin(Math.Clamp(socket.Enter.MouthSlope, -1f, 1f))) / DeformMath.RadiansPerDegree);
                ups.Add(MathF.Abs(socket.Enter.MouthMiss.Y) * (me.Editor?.WorldPerModel ?? 1f));
                headMost = MathF.Max(headMost, socket.Enter.HeadMeets.Length() / DeformMath.RadiansPerDegree);
            }
        }

        if (frames == 0)
            return null;
        if (room == float.MaxValue)
            room = 0f;

        Console.WriteLine(FormattableString.Invariant($"      {which}: in to {deepestAsked * 100f:F1} cm; of its part well inside {MathF.Max(through, 0f):P1} shows at the most, with the tip {throughDepth * 100f:F1} cm in; worst under the skin outside {sunk * 100f:F1} cm, {-sunkAt * 100f:F1} cm before the opening with the tip {sunkDepth * 100f:F1} cm in"));
        if (measured == 0)
            Console.WriteLine($"    not measured: {frames} frames, {stroked} stroking, {notReady} with the pose not ready, {noSkin} with no skin to measure by ({(me.Surface?.WholeSkin is { } w ? $"{w.Count} skin points" : "no whole skin")})");

        slopes.Sort();
        ups.Sort();
        return new Plugged($"{Path.GetFileName(folder.TrimEnd('\\', '/'))[9..]} body {who + 1} x{stage.Size:F2}, {which.ToString().ToLowerInvariant()}", room, deepest,
            MathF.Max(through, 0f), sunk == float.MinValue ? 0f : MathF.Max(sunk, 0f), opened, bulged, inFrames / (float)frames,
            slopes.Count > 0 ? slopes[slopes.Count / 2] : 0f, slopes.Count > 0 ? slopes[^1] : 0f, headMost, ups.Count > 0 ? ups[ups.Count / 2] : 0f, ups.Count > 0 ? ups[^1] : 0f);
    }
}
