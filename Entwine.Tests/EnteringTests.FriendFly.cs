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
    /// <summary> "friend-fly FOLDER... [obj=PATH] [model=ID] [sockets=...] [seconds=S] [each=N]": the floating friend on a saved real body as the game runs it, frame by frame and in the
    /// game's order: the engine's step on what was asked a frame before, then what the friend's service does with its answer (the dock, the strokes, the flight, as in
    /// OrbiterService.FlyIn), the toy posed by its model and bent by the chain (OrbiterModel.Bend), and the next ask. Measured against the body as it is drawn after the step:
    /// how far the toy's middle line misses the opening where it crosses it, at what slant, how deep it goes, and how often the engine had no answer or it was not seated. </summary>
    internal static int FriendFly(string[] args)
    {
        string? Said(string key) => args.FirstOrDefault(a => a.StartsWith(key + "=", StringComparison.Ordinal)) is { } a ? a[(key.Length + 1)..] : null;
        var each = Said("each") is { } n ? int.Parse(n) : 1;
        var seconds = Said("seconds") is { } s ? float.Parse(s, System.Globalization.CultureInfo.InvariantCulture) : 6f;
        var openings = (Said("sockets") ?? "vagina,anus,mouth").Split(',').Select(o => o.Trim().ToLowerInvariant() switch
        {
            "vagina" => FriendSocket.Vagina, "anus" => FriendSocket.Anus, "mouth" => FriendSocket.Mouth, _ => FriendSocket.None,
        }).Where(o => o != FriendSocket.None).ToArray();
        OrbiterModel? model;
        if (Said("model") is { } builtIn)
            model = OrbiterModels.Of(builtIn);
        else if (Said("obj") is { } path && File.Exists(path))
            model = OwnModels.Load(path, out _);
        else
            model = OrbiterModels.Of("dildo");
        if (model is not { Fit: { } fit, Sliced: true })
        {
            Console.WriteLine("no toy to try: it must go in and be in slices");
            return 1;
        }

        Console.WriteLine(FormattableString.Invariant($"the toy: {model.Name}, goes in {fit.Length * 100f:F1} cm, {fit.Radius * 200f:F1} cm thick, flown and stroked as in the game"));
        var all = new List<(string What, Flown Got)>();
        foreach (var folder in args.Where(Directory.Exists))
        {
            var scene = ReadScene(folder);
            var random = new Random(5);
            for (var who = 0; who < scene.Bodies.Count; who++)
            {
                if (scene.Bodies[who].NoAdult || !scene.Bodies[who].Local)
                    continue;

                for (var k = 0; k < each; k++)
                {
                    foreach (var which in openings)
                    {
                        if (FlyOnce(scene, who, which, model, fit, random, seconds) is { } one)
                            all.Add(($"{Path.GetFileName(folder.TrimEnd('\\', '/'))[9..]} body {who + 1}, {which.ToString().ToLowerInvariant()}", one));
                    }
                }
            }
        }

        foreach (var (what, got) in all)
        {
            Console.WriteLine(FormattableString.Invariant(
                $"  {what}: seated after {got.SeatedAt:F1} s; then {got.Answered:P0} of frames answered, {got.Seated:P0} seated, {got.Stroking:P0} stroking; in to {got.Deepest * 100f:F1} cm as drawn, {got.UsualDepth * 100f:F1} usually"));
            Console.WriteLine(FormattableString.Invariant(
                $"      its middle line misses the opening by {got.Miss * 1000f:F1} mm usually, {got.MissMost * 1000f:F1} at the most; {got.Slant:F1} degrees off the way in usually, {got.SlantMost:F1} at the most; the drawn toy lies {got.Lag * 1000f:F1} mm off the engine's chain at its root"));
            Console.WriteLine(FormattableString.Invariant(
                $"      its shaft as drawn passes the opening {got.Centred * 1000f:F1} mm off its middle usually, {got.CentredMost * 1000f:F1} at the most, {got.CentredShallower * 1000f:F1} at the most while its root is 3 cm out or more"));
        }

        return all.Count > 0 ? 0 : 1;
    }

    /// <summary> What came of one flight in: when it first lay seated, the shares of frames after that with an answer, seated and stroking; how deep its drawn tip went past the
    /// opening at the most and usually; where its drawn middle line crosses the opening's plane, off the opening (usually, at the most), its slant there against the way in,
    /// and how far its root is from the engine's own root (the frame between them). </summary>
    private sealed record Flown(float SeatedAt, float Answered, float Seated, float Stroking, float Deepest, float UsualDepth, float Miss, float MissMost, float Slant, float SlantMost, float Lag, float Centred, float CentredMost, float CentredShallower);

    private static Flown? FlyOnce(SavedScene scene, int who, FriendSocket which, OrbiterModel model, OrbiterFit fit, Random random, float seconds)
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
        me.Surface = SkinAsInGame(scene, body, me);
        var socket = me.Sockets.FirstOrDefault(s => s.Setup.Template == template);
        if (socket == null || me.Editor is not { } editor)
            return null;

        var (engine, friend, flight, stroke, pose) = (stage.World.Engine, me.Friend, new Flight(), new InAndOut(), new CumStandInPose());
        var start = editor.RootPosition + new Vector3(0.6f, 1.2f, 0.5f);
        var (clock, seatedAt, frames, answered, seated, stroking) = (0f, -1f, 0, 0, 0, 0);
        var (depths, misses, slants, lags, centred) = (new List<float>(), new List<float>(), new List<float>(), new List<float>(), new List<float>());
        var mesh = model.Build();
        var drawnAt = new Vector3[mesh.Vertices.Length];
        var shallower = new List<float>();
        var tip = fit.Tip;
        var (everKnown, steps) = (0, 0);
        // The service runs after the engine's step, as in the game: inside it here, while the pose is there; the engine's next step takes what it asked.
        var (lastClock, failed) = (stage.Clock, (string?)null);
        stage.World.AfterStep = () =>
        {
            try
            {
                Serve();
            }
            catch (Exception e)
            {
                failed ??= e.ToString();
            }
        };

        void Serve()
        {
            var dt = MathF.Max(stage.Clock - lastClock, 1e-4f);
            lastClock = stage.Clock;
            clock = stage.Clock;
            if (me.Editor is not { Ready: true } now)
                return;

            // The service with the step's answer: its dock, its strokes, its flight.
            var user = now.RootPosition;
            var middle = user + new Vector3(0f, 1.2f, 0f);
            var known = engine.FriendAnswered(me) && friend.At != null;
            (everKnown, steps) = (everKnown + (known ? 1 : 0), steps + 1);
            Dock? dock = known ? new Dock(friend.Open, -friend.Into, friend.Under, Into: true) : null;
            var depth = stroke.Step(dock != null && flight.Seated, fit.Length, 1f, dt);
            var (point, turn) = flight.Step(dock, user, middle, start, Quaternion.Identity, true, dt, depth);
            var place = point - Vector3.Transform(tip, turn);
            model.Pose(pose, place, turn, 1f, clock);
            var bent = engine.FriendShaped(me);
            if (bent)
                model.Bend(pose, place, turn, 1f, friend);

            // The next ask.
            (friend.Asked, friend.Socket, friend.Most, friend.Radius) = (true, which, fit.Length, fit.Radius);
            (friend.Seated, friend.Depth) = (flight.Share >= 1f, flight.Share >= 1f ? depth - flight.Left : 0f);

            if (seatedAt < 0f && flight.Seated)
                seatedAt = clock;
            if (seatedAt < 0f || clock < seatedAt + 1.5f)
                return;

            frames++;
            answered += known ? 1 : 0;
            seated += flight.Seated ? 1 : 0;
            stroking += stroke.Stroking ? 1 : 0;
            if (!known || friend.At == null)
                return;

            // The opening as the body is drawn now, and its way in; the toy's middle line as drawn, joint by joint, its tip past the last.
            var (open, into) = (friend.Open, friend.Into);
            var line = new Vector3[OrbiterModel.Slices + 1];
            for (var k = 0; k < OrbiterModel.Slices; k++)
            {
                var b = pose.Bones[1 + k];
                line[k] = b.At + Vector3.Transform(model.Joint(k) * b.Size, b.Turn);
            }

            var last = pose.Bones[OrbiterModel.Slices];
            line[OrbiterModel.Slices] = last.At + Vector3.Transform(fit.Tip * last.Size, last.Turn);
            for (var k = 0; k < OrbiterModel.Slices; k++)
            {
                var (a, b) = (Vector3.Dot(line[k] - open, into), Vector3.Dot(line[k + 1] - open, into));
                if (a > 0f || b < 0f)
                    continue;

                var share = Math.Abs(b - a) > 1e-6f ? -a / (b - a) : 0f;
                var crosses = Vector3.Lerp(line[k], line[k + 1], share);
                misses.Add(Vector3.Distance(crosses, open));
                var along = Vector3.Normalize(line[k + 1] - line[k]);
                slants.Add(MathF.Acos(Math.Clamp(Vector3.Dot(along, into), -1f, 1f)) / DeformMath.RadiansPerDegree);
                break;
            }

            depths.Add(MathF.Max(Vector3.Dot(line[OrbiterModel.Slices] - open, into), 0f));

            // Its shaft as drawn where it passes the opening, as the eye sees it: where its skin crosses the opening's plane, edge by edge, the middle of that against the
            // opening's own.
            var one = Vector3.Normalize(Vector3.Cross(into, MathF.Abs(into.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
            var two = Vector3.Cross(into, one);
            for (var i = 0; i < mesh.Vertices.Length; i++)
            {
                var b = pose.Bones[mesh.Vertices[i].Bone];
                drawnAt[i] = b.At + Vector3.Transform(mesh.Vertices[i].At * b.Size, b.Turn) - open;
            }

            var (low, high, there) = (new Vector2(float.MaxValue), new Vector2(float.MinValue), 0);
            for (var i = 0; i + 2 < mesh.Indices.Length; i += 3)
            {
                for (var e = 0; e < 3; e++)
                {
                    var (from, to) = (mesh.Indices[i + e], mesh.Indices[i + (e + 1) % 3]);
                    if (mesh.Vertices[from].Bone is < 1 or > OrbiterModel.Slices || mesh.Vertices[to].Bone is < 1 or > OrbiterModel.Slices)
                        continue;

                    var (a, c) = (Vector3.Dot(drawnAt[from], into), Vector3.Dot(drawnAt[to], into));
                    if ((a > 0f) == (c > 0f))
                        continue;

                    var p = Vector3.Lerp(drawnAt[from], drawnAt[to], a / (a - c));
                    var flat = new Vector2(Vector3.Dot(p, one), Vector3.Dot(p, two));
                    (low, high, there) = (Vector2.Min(low, flat), Vector2.Max(high, flat), there + 1);
                }
            }

            if (there >= 8)
            {
                centred.Add(((low + high) / 2f).Length());
                if (depth < fit.Length - 0.03f)
                    shallower.Add(centred[^1]);
            }
            if (bent)
                lags.Add(Vector3.Distance(line[0], friend.Bent[0]));
        }

        while (stage.Clock - lastClock < seconds + 1f && clock < seconds && failed == null)
            stage.Step([]);
        if (failed != null)
            Console.WriteLine($"  {which}: the service's frame failed: {failed}");

        if (frames == 0)
        {
            Console.WriteLine(FormattableString.Invariant($"  {which}: never seated long enough: {steps} steps, {everKnown} answered, share {flight.Share:F2}, left {flight.Left * 100f:F1} cm, seated at {seatedAt:F1} s of {clock:F1}"));
            return null;
        }

        static float Mid(List<float> v) => v.Count == 0 ? float.NaN : v.OrderBy(x => x).ElementAt(v.Count / 2);
        return new Flown(seatedAt, answered / (float)frames, seated / (float)frames, stroking / (float)frames, depths.DefaultIfEmpty(0f).Max(), Mid(depths),
            Mid(misses), misses.DefaultIfEmpty(float.NaN).Max(), Mid(slants), slants.DefaultIfEmpty(float.NaN).Max(), Mid(lags), Mid(centred), centred.DefaultIfEmpty(float.NaN).Max(),
            shallower.DefaultIfEmpty(float.NaN).Max());
    }
}
