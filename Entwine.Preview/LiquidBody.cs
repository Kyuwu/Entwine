using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using Entwine.Fluid;

namespace Entwine.Preview;

/// <summary>
/// The liquid drawer on a real body: the legs and body models of a saved scene, standing as they are modelled, drawn into a picture with their depth; the
/// cum sim shoots onto them and lands on their skin; the liquid is drawn from a few cameras at a few moments. For judging the look on skin, the way the
/// game shows it, rather than on a made-up board.
/// </summary>
internal static unsafe partial class LiquidChecks
{
    /// <summary> The skin's colour in the picture (before light), as the game shows a light skin. </summary>
    private static readonly Vector3 SkinTone = new(0.93f, 0.76f, 0.66f);

    /// <summary> "liquid-body [models...] [pictures]": the models (.mdl files) to shoot at, and where the pictures go. </summary>
    public static int RunBody(IReadOnlyList<string> models, string output)
    {
        (passed, failed) = (0, 0);
        Directory.CreateDirectory(output);

        var body = BodyMesh.Load(models, out var said);
        Console.WriteLine($"      {said}");
        if (body == null)
        {
            Console.WriteLine("FAIL  liquid on a body: no model could be read");
            return 1;
        }

        nint device = 0, context = 0;
        uint level = 0xb000, got = 0;
        var hr = D3D11CreateDevice(0, 5, 0, 0, &level, 1, 7, &device, &got, &context);
        if (hr < 0)
        {
            Console.WriteLine($"FAIL  liquid on a body: Windows' software Direct3D 11 could not be had (0x{hr:X8})");
            return 1;
        }

        try
        {
            var world = new BodyWorld(body);
            Console.WriteLine($"      the body: {body.Triangles.Length / 3} triangles, {world.Count} skin points; from y {body.Low.Y:F2} to {body.High.Y:F2} m");

            var crotch = body.Crotch;
            var (darkPixels, coveredPixels) = (0, 0);
            float[] moments = [0.12f, 1.2f, 4f, 15f];
            string[] when = ["shot", "landed", "later", "much-later"];

            // The same shots each time (the same random numbers), onto skin as the cum sim knows it; the shapes at each moment.
            (List<FluidPiece[]> Films, List<FluidPiece[]> Glue) Shoot(BodyWorld world, List<Vector3> landedAt)
            {
                var sim = new FluidSim(world, 4000);
                var shapes = new FluidPieces();
                bool[] shown = [true, true];
                Vector3[] colours = [FluidLook.UsualColour, FluidLook.UsualColour];
                var random = new Random(11);
                const float dt = 1f / 60f;

                // A partner in front, the penis a little above the hips, aimed at the lower belly: pulses the way FluidScene makes them (amount and thickness
                // halfway, strength falling from 1).
                var tip = crotch + new Vector3(0.0f, 0.12f, 0.32f);
                var line = Vector3.Normalize(new Vector3(0f, 0.05f, -1f));
                var pulses = new List<(float Start, float For, float Speed, float Rate, float Radius, Vector2 From, Vector2 To)>();
                var start = 0f;
                for (var p = 0; p < 5; p++)
                {
                    var strength = 1f - 0.17f * p;
                    var amount = 0.5f;
                    var thick = 0.5f;
                    var from = InDisc(random) * FluidScene.AimSpread;
                    var to = from + Vector2.Normalize(InDisc(random) + new Vector2(0f, 1e-3f)) * FluidScene.AimSweep * (0.5f + 0.5f * (float)random.NextDouble());
                    pulses.Add((start, 0.10f + 0.20f * strength * (0.6f + 0.4f * amount), (1.3f + 2.4f * strength) * (0.8f + 0.45f * amount), 220f + 320f * amount,
                        (0.0022f + 0.0028f * thick) * (0.85f + 0.3f * strength), from, to));
                    start += 0.55f;
                }

                var snapshots = new List<FluidPiece[]>();
                var glue = new List<FluidPiece[]>();
                var next = 0;
                var carry = new float[pulses.Count];
                var last = Enumerable.Repeat(-1, pulses.Count).ToArray();
                var lastGeneration = new int[pulses.Count];
                for (var frame = 0; next < moments.Length; frame++)
                {
                    var time = frame * dt;
                    for (var p = 0; p < pulses.Count; p++)
                    {
                        var pulse = pulses[p];
                        var t = time - pulse.Start;
                        if (t < 0f || t > pulse.For)
                            continue;

                        var speed = pulse.Speed * (1f - 0.3f * t / pulse.For);
                        var way = Aimed(line, Vector2.Lerp(pulse.From, pulse.To, t / pulse.For));
                        carry[p] += pulse.Rate * dt;
                        var count = (int)carry[p];
                        carry[p] -= count;
                        for (var k = 0; k < count; k++)
                        {
                            var jitter = RandomDirection(random) * speed * 0.02f;
                            var outFor = dt * (count - k) / count;
                            var at = tip + way * (pulse.Radius * 1.2f + speed * outFor) + RandomDirection(random) * pulse.Radius * 0.3f;
                            var linkTo = sim.Alive(last[p], lastGeneration[p]) && sim.State[last[p]] == DropState.Air ? last[p] : -1;
                            var radius = pulse.Radius * (0.8f + 0.4f * (float)random.NextDouble());
                            last[p] = sim.Emit(at, way * speed + jitter, radius, 1, 600f, linkTo, -1, 0.3f);
                            lastGeneration[p] = last[p] >= 0 ? sim.Generation[last[p]] : 0;
                        }
                    }

                    sim.Step(dt, 0.5f, 0.5f);
                    if (time + dt * 0.5f < moments[next])
                        continue;

                    var shapeCount = shapes.Gather(sim, shown, colours);
                    snapshots.Add(shapes.Pieces.AsSpan(0, shapeCount).ToArray());
                    glue.Add(shapes.Pieces.AsSpan(0, shapes.GatherGlue(sim, shown, colours)).ToArray());
                    Console.WriteLine($"      at {moments[next]:F2} s: {sim.Flying} flying, {sim.OnSkin} on skin, {sim.OnFloor} on the floor; {shapeCount} shapes");
                    if (next == moments.Length - 1)
                    {
                        for (var i = 0; i < sim.Used; i++)
                        {
                            if (sim.State[i] == DropState.Stuck)
                                landedAt.Add(sim.At[i]);
                        }
                    }

                    next++;
                }
                return (snapshots, glue);
            }

            var landedAt = new List<Vector3>();
            var (snapshots, glueShots) = Shoot(world, landedAt);

            // Cameras like the game's (reversed depth, no far plane), on where the cum landed: the whole front, closer from the side, and close up.
            var middle = landedAt.Count > 0 ? landedAt.Aggregate(Vector3.Zero, (s, p) => s + p) / landedAt.Count : crotch;
            Console.WriteLine($"      landed round ({middle.X:F2}, {middle.Y:F2}, {middle.Z:F2}), the crotch at ({crotch.X:F2}, {crotch.Y:F2}, {crotch.Z:F2})");
            (string Name, Vector3 Eye, Vector3 At, float Fov)[] cameras =
            [
                ("front", middle + new Vector3(0.08f, 0.08f, 0.95f), middle + new Vector3(0f, 0.02f, 0f), 0.75f),
                ("side", middle + new Vector3(0.30f, 0.04f, 0.42f), middle, 0.6f),
                ("close", middle + new Vector3(0.05f, 0.03f, 0.22f), middle, 0.55f),
            ];

            // The game's camera read a frame off its depth (the camera moved 4 cm): with the right one as the other reading, the graphics card picks that.
            {
                var close = cameras[^1];
                var scene = BodyScene(body, Reversed(close.Eye, close.At, close.Fov));
                FluidCamera.From(Matrix4x4.CreateTranslation(new Vector3(0.04f, 0.01f, 0f)) * scene.Camera.ViewProj, out var off);
                var right = Frame(device, context, scene, FormatBgra, snapshots[^2], 0, 0, "the body, the right camera", out _);
                var picked = Frame(device, context, scene, FormatBgra, snapshots[^2], 0, 0, "the body, a camera 4 cm off read first", out _, off);
                var wrong = Frame(device, context, scene, FormatBgra, snapshots[^2], 0, 0, "the body, only a camera 4 cm off", out _, off, withSecond: false);
                Save(Path.Combine(output, "body-close-camera-off.png"), wrong);
                var (fitDiff, offDiff) = (Difference(right, picked), Difference(right, wrong));
                Console.WriteLine($"      a camera 4 cm off read first: the picture differs {fitDiff:F4} from the right one; with only the off camera {offDiff:F4}");
                Check($"a camera read a frame off its depth is passed over for the one that fits it (the picture differs {fitDiff:F4}; with only the off one {offDiff:F4})",
                    fitDiff < 0.002f && offDiff > 0.004f);
            }

            // The same as glue models: the glue is sorted into screen tiles on the processor before the graphics card picks its camera, so it has to be
            // there under each camera it may pick, or a frame shows none of it (or scraps).
            {
                var close = cameras[^1];
                var scene = BodyScene(body, Reversed(close.Eye, close.At, close.Fov));
                FluidCamera.From(Matrix4x4.CreateTranslation(new Vector3(0.04f, 0.01f, 0f)) * scene.Camera.ViewProj, out var off);
                var right = Frame(device, context, scene, FormatBgra, glueShots[^2], 0, 0, "glue models, the right camera", out _, style: FluidRenderer.Styles.Glue);
                var picked = Frame(device, context, scene, FormatBgra, glueShots[^2], 0, 0, "glue models, a camera 4 cm off read first", out _, off,
                    style: FluidRenderer.Styles.Glue);
                var wrong = Frame(device, context, scene, FormatBgra, glueShots[^2], 0, 0, "glue models, only a camera 4 cm off", out _, off, withSecond: false,
                    style: FluidRenderer.Styles.Glue);
                Save(Path.Combine(output, "glue-close-camera-off-picked.png"), picked);
                var (fitDiff, offDiff, shown) = (Difference(right, picked), Difference(right, wrong), Changed(scene.Rgb, right));
                Console.WriteLine($"      glue models, a camera 4 cm off read first: the picture differs {fitDiff:F4} from the right one; with only the off camera {offDiff:F4}");
                Check($"glue models: a camera read a frame off its depth is passed over for the one that fits it, all of the glue there (the picture differs {fitDiff:F4}; with only the off one {offDiff:F4}; {shown} pixels of glue)",
                    fitDiff < 0.002f && offDiff > 0.004f && shown > 2000);
            }

            // The game's estimate of the skin can lie off the body it draws: with the skin the drops ride on 1.5 cm inside the drawn body, landed cum is moved
            // onto the drawn surface and still lies whole on it, not in scraps.
            {
                var close = cameras[^1];
                var scene = BodyScene(body, Reversed(close.Eye, close.At, close.Fov));
                var inside = Shoot(new BodyWorld(body, 0.015f), new List<Vector3>()).Films;
                var right = Frame(device, context, scene, FormatBgra, snapshots[^2], 0, 0, "the body, the skin where it is drawn", out _);
                var off = Frame(device, context, scene, FormatBgra, inside[^2], 0, 0, "the body, the skin 1.5 cm inside", out _);
                Save(Path.Combine(output, "body-close-skin-inside.png"), off);
                var (onSkin, offSkin) = (Changed(scene.Rgb, right), Changed(scene.Rgb, off));
                Console.WriteLine($"      the skin the drops ride on 1.5 cm inside the drawn body: {offSkin} pixels of cum, against {onSkin} with it where it is drawn");
                Check($"with the skin the drops ride on 1.5 cm inside the drawn body, landed cum still lies whole on it ({offSkin} pixels against {onSkin})", offSkin >= onSkin * 3 / 4);
            }

            // Now and then the game's depth holds nothing of the scene for a frame: the depth kept from the frame before stands in, and the cum stays as it
            // was; with nothing kept (from the first frame on) landed cum cannot be laid and goes, which shows the check can tell.
            {
                var close = cameras[^1];
                var scene = BodyScene(body, Reversed(close.Eye, close.At, close.Fov));
                var right = Frame(device, context, scene, FormatBgra, snapshots[^2], 0, 0, "the body, every frame's depth right", out _);
                var standIn = Frame(device, context, scene, FormatBgra, snapshots[^2], 0, 0, "the body, the last frames' depth empty", out _, blankFrom: 3);
                var none = Frame(device, context, scene, FormatBgra, snapshots[^2], 0, 0, "the body, every frame's depth empty", out _, blankFrom: 0);
                var (kept, gone) = (Difference(right, standIn), Difference(right, none));
                Console.WriteLine($"      a frame whose depth holds nothing: it differs {kept:F4} from a right one with the kept depth standing in; {gone:F4} with nothing kept");
                Check($"a frame whose depth holds nothing of the scene still shows the cum as it was (it differs {kept:F4}; with nothing kept {gone:F4})", kept < 0.002f && gone > 0.005f);
            }

            // Cum flowing out of the pussy, as glue models: the gush as the penis comes out, then the ooze, the way FluidScene lets it out.
            {
                var sim = new FluidSim(world, 4000);
                var shapes = new FluidPieces();
                bool[] shown = [true, true];
                Vector3[] colours = [FluidLook.UsualColour, FluidLook.UsualColour];
                var random = new Random(5);
                const float dt = 1f / 60f, radius = 0.0033f;
                // The opening faces forward and down, as a vulva of a standing body does; its middle is the skin nearest the crotch.
                var centre = world.Nearest(0, crotch + new Vector3(0f, -0.015f, 0f), 0.05f);
                world.SkinAt(0, Math.Max(centre, 0), out var opening, out _);
                var outward = Vector3.Normalize(new Vector3(0f, -0.4f, 1f));
                var down = Vector3.Normalize(-Vector3.UnitY - outward * Vector3.Dot(-Vector3.UnitY, outward));
                var across = Vector3.Normalize(Vector3.Cross(outward, down));
                float amount = 1.2f, seep = 0f, ooze = 0f;
                int last = -1, lastGeneration = 0;
                float[] at = [1f, 4f, 10f];
                var flows = new List<FluidPiece[]>();
                for (var frame = 0; flows.Count < at.Length; frame++)
                {
                    var time = frame * dt;
                    if (time < 2.5f)
                    {
                        seep += 160f * amount * MathF.Exp(-time / 0.9f) * dt;
                        for (; seep >= 1f; seep -= 1f)
                        {
                            amount -= 0.004f;
                            var angle = (float)random.NextDouble() * MathF.Tau;
                            var round = (across * MathF.Cos(angle) + down * MathF.Sin(angle)) * (0.006f + 0.008f * (float)random.NextDouble());
                            var point = world.Nearest(0, opening + round + down * 0.008f + outward * 0.004f, 0.03f);
                            if (point >= 0)
                                sim.Place(0, point, radius * (1f + 0.4f * (float)random.NextDouble()), 0, 600f);
                        }
                    }
                    else if (time < FluidScene.OozeFor)
                    {
                        ooze += FluidScene.OozeRate * MathF.Min(amount, 1.5f) * MathF.Exp(-(time - 2.5f) / FluidScene.OozeFades) * dt;
                        for (; ooze >= 1f; ooze -= 1f)
                        {
                            var point = world.Nearest(0, opening + outward * 0.003f + down * 0.007f, 0.03f);
                            if (point < 0)
                                break;

                            var linkTo = sim.Alive(last, lastGeneration) && sim.State[last] == DropState.Stuck ? last : -1;
                            last = sim.Place(0, point, radius * (1f + 0.3f * (float)random.NextDouble()), 0, 600f, linkTo);
                            lastGeneration = last >= 0 ? sim.Generation[last] : 0;
                            amount -= 0.003f;
                        }
                    }

                    sim.Step(dt, 0.5f, 0.5f);
                    if (time + dt * 0.5f >= at[flows.Count])
                        flows.Add(shapes.Pieces.AsSpan(0, shapes.GatherGlue(sim, shown, colours)).ToArray());
                }

                (string Name, Vector3 Eye, Vector3 At)[] views =
                [
                    ("front", opening + new Vector3(0.02f, -0.06f, 0.30f), opening + new Vector3(0f, -0.05f, 0f)),
                    ("side", opening + new Vector3(0.20f, -0.10f, 0.20f), opening + new Vector3(0f, -0.06f, 0f)),
                ];
                foreach (var view in views)
                {
                    var scene = BodyScene(body, Reversed(view.Eye, view.At, 0.6f));
                    for (var m = 0; m < flows.Count; m++)
                    {
                        var flowing = Frame(device, context, scene, FormatBgra, flows[m], 0, 0, $"cum flowing out, {view.Name}, at {at[m]:F0} s", out var counts, style: FluidRenderer.Styles.Glue);
                        Save(Path.Combine(output, $"flow-{view.Name}-{at[m]:F0}s.png"), flowing);
                        Check($"cum flowing out shows ({view.Name}, {at[m]:F0} s: {Changed(scene.Rgb, flowing)} pixels changed)", Changed(scene.Rgb, flowing) > 200);
                    }
                }
            }

            // A frame saved the way the game saves one ("Save this scene"), drawn again from its files: the same picture.
            {
                var close = cameras[^1];
                var scene = BodyScene(body, Reversed(close.Eye, close.At, close.Fov));
                var folder = Path.Combine(output, "saved-frame");
                FluidRenderer.CaptureInto = folder;
                var drawn = Frame(device, context, scene, FormatBgra, snapshots[^2], 0, 0, "the body, a frame saved", out _);
                FluidRenderer.CaptureInto = null;
                var saved = Load(Path.Combine(folder, "0"), out var why);
                Check($"a frame saved as the game saves one can be read again ({(saved == null ? why : $"{saved.Pieces.Length} pieces, {saved.Cameras.Length} camera")})", saved != null);
                if (saved != null)
                {
                    var again = Frame(device, context, new Scene(saved.Before, saved.Depth, saved.Cameras[0]), saved.Bgra ? FormatBgra : FormatRgba, saved.Pieces, saved.DepthMode, 0,
                        "the body, the saved frame drawn again", out _, second: saved.Cameras.Length > 1 ? saved.Cameras[1] : null, lookAs: saved.Look, style: saved.Style);
                    var apart = Difference(drawn, again);
                    Console.WriteLine($"      a saved frame drawn again from its files differs {apart:F4} from the frame itself");
                    Check($"a saved frame drawn again from its files is the frame itself (it differs {apart:F4})", apart < 0.003f);
                }

                // As glue models: saved so, and drawn again so.
                var glueFolder = Path.Combine(output, "saved-glue-frame");
                FluidRenderer.CaptureInto = glueFolder;
                var glueDrawn = Frame(device, context, scene, FormatBgra, glueShots[^2], 0, 0, "the body as glue models, a frame saved", out _, style: FluidRenderer.Styles.Glue);
                FluidRenderer.CaptureInto = null;
                var savedGlue = Load(Path.Combine(glueFolder, "0"), out var glueWhy);
                Check($"a frame of glue models saved says so ({(savedGlue == null ? glueWhy : savedGlue.Style.ToString())})", savedGlue?.Style == FluidRenderer.Styles.Glue);
                if (savedGlue != null)
                {
                    var glueAgain = Frame(device, context, new Scene(savedGlue.Before, savedGlue.Depth, savedGlue.Cameras[0]), savedGlue.Bgra ? FormatBgra : FormatRgba, savedGlue.Pieces,
                        savedGlue.DepthMode, 0, "the body as glue models, the saved frame drawn again", out _, second: savedGlue.Cameras.Length > 1 ? savedGlue.Cameras[1] : null,
                        lookAs: savedGlue.Look, style: savedGlue.Style);
                    var glueApart = Difference(glueDrawn, glueAgain);
                    Console.WriteLine($"      a saved frame of glue models drawn again from its files differs {glueApart:F4} from the frame itself");
                    Check($"a saved frame of glue models drawn again from its files is the frame itself (it differs {glueApart:F4})", glueApart < 0.003f);
                }
            }

            foreach (var camera in cameras)
            {
                var scene = BodyScene(body, Reversed(camera.Eye, camera.At, camera.Fov));
                Save(Path.Combine(output, $"body-{camera.Name}-before.png"), scene.Rgb);
                for (var m = 0; m < snapshots.Count; m++)
                {
                    var asGlue = Frame(device, context, scene, FormatBgra, glueShots[m], 0, 0, $"the body as glue models, {camera.Name}, at {moments[m]:F2} s", out var glueCounts,
                        style: FluidRenderer.Styles.Glue);
                    Save(Path.Combine(output, $"glue-{camera.Name}-{when[m]}.png"), asGlue);
                    var (glueDark, glueCovered) = Darkened(scene.Rgb, asGlue);
                    (darkPixels, coveredPixels) = (darkPixels + glueDark, coveredPixels + glueCovered);
                    // Judged by the picture: the software graphics card does not always finish counting pixels in time for a frame this slow to draw.
                    var glueShown = Changed(scene.Rgb, asGlue);
                    if (m > 0)
                        Check($"glue models show on the body ({camera.Name}, {moments[m]:F2} s: {glueShown} pixels changed)", glueShown > 200);
                    var shownNow = Frame(device, context, scene, FormatBgra, snapshots[m], 0, 0, $"the body, {camera.Name}, at {moments[m]:F2} s", out var counts);
                    Save(Path.Combine(output, $"body-{camera.Name}-{when[m]}.png"), shownNow);
                    if (m > 0 && camera.Name == "front")
                        Console.WriteLine($"      {camera.Name} at {moments[m]:F2} s: {counts.Laid} px laid, {Spots(scene.Rgb, shownNow)} separate spots");
                    var (dark, covered) = Darkened(scene.Rgb, shownNow);
                    (darkPixels, coveredPixels) = (darkPixels + dark, coveredPixels + covered);
                }
            }

            Console.WriteLine($"      pixels the cum covers that came out less than half as bright as the skin under them: {darkPixels} of {coveredPixels}");
            Check($"cum never comes out black over skin ({darkPixels} of {coveredPixels} covered pixels less than half as bright as the skin under them)",
                darkPixels * 500 <= coveredPixels);
        }
        finally
        {
            D3D.Release(context);
            D3D.Release(device);
        }

        Console.WriteLine($"the liquid on a body: {passed} passed, {failed} failed");
        return failed > 0 ? 1 : 0;
    }

    /// <summary> Of the pixels the cum changed over lit skin, how many came out less than half as bright as the skin was, and how many there were. </summary>
    private static (int Dark, int Covered) Darkened(float[] before, float[] after)
    {
        var (dark, covered) = (0, 0);
        for (var p = 0; p < before.Length / 3; p++)
        {
            var was = 0.299f * before[p * 3] + 0.587f * before[p * 3 + 1] + 0.114f * before[p * 3 + 2];
            var now = 0.299f * after[p * 3] + 0.587f * after[p * 3 + 1] + 0.114f * after[p * 3 + 2];
            if (was < 0.2f || MathF.Abs(now - was) < 0.02f)
                continue;

            covered++;
            if (now < was * 0.5f)
                dark++;
        }

        return (dark, covered);
    }

    /// <summary> How far apart two pictures are: the mean difference of their colours. </summary>
    private static float Difference(float[] a, float[] b)
    {
        var sum = 0.0;
        for (var i = 0; i < a.Length; i++)
            sum += MathF.Abs(a[i] - b[i]);
        return (float)(sum / a.Length);
    }

    private static Vector2 InDisc(Random random)
    {
        var a = MathF.Tau * (float)random.NextDouble();
        var r = MathF.Sqrt((float)random.NextDouble());
        return new Vector2(r * MathF.Cos(a), r * MathF.Sin(a));
    }

    /// <summary> As the game turns a shot off the penis's line (FluidScene). </summary>
    private static Vector3 Aimed(Vector3 way, Vector2 off)
    {
        var one = Vector3.Normalize(MathF.Abs(way.Y) < 0.9f ? Vector3.Cross(way, Vector3.UnitY) : Vector3.Cross(way, Vector3.UnitX));
        var two = Vector3.Cross(way, one);
        return Vector3.Normalize(way + one * MathF.Tan(off.X) + two * MathF.Tan(off.Y));
    }

    private static Vector3 RandomDirection(Random random)
    {
        var z = (float)random.NextDouble() * 2f - 1f;
        var a = (float)random.NextDouble() * MathF.Tau;
        var s = MathF.Sqrt(1f - z * z);
        return new Vector3(s * MathF.Cos(a), s * MathF.Sin(a), z);
    }

    /// <summary> A camera like the game's: reversed depth with no far plane, for the picture's shape. </summary>
    private static Matrix4x4 Reversed(Vector3 eye, Vector3 at, float fov)
    {
        var view = Matrix4x4.CreateLookAt(eye, at, Vector3.UnitY);
        const float near = 0.05f;
        var aspect = Width / (float)Height;
        var f = 1f / MathF.Tan(fov / 2f);
        return view * new Matrix4x4(f / aspect, 0, 0, 0, 0, f, 0, 0, 0, 0, 0, -1, 0, 0, near, 0);
    }

    /// <summary> The body seen through a camera: lit skin, a floor and a dark room behind; its depth as the game keeps it. </summary>
    private static Scene BodyScene(BodyMesh body, in Matrix4x4 viewProj)
    {
        if (!FluidCamera.From(viewProj, out var camera))
            throw new InvalidOperationException("the camera did not work out");

        var (w, h) = ((int)Width, (int)Height);
        var rgb = new float[w * h * 3];
        var depth = new float[w * h];
        var near = new float[w * h];
        Array.Fill(near, float.MaxValue);
        var normal = new Vector3[w * h];
        var background = camera.Reversed ? 0f : 1f;
        Array.Fill(depth, background);

        // The triangles, nearest kept per pixel.
        var tris = body.Triangles;
        var at = body.Positions;
        Span<Vector3> screen = stackalloc Vector3[3];
        Span<float> dist = stackalloc float[3];
        for (var k = 0; k + 2 < tris.Length; k += 3)
        {
            var ok = true;
            for (var c = 0; c < 3; c++)
            {
                var p = at[tris[k + c]];
                var clip = Vector4.Transform(new Vector4(p, 1f), viewProj);
                if (clip.W <= 1e-4f)
                {
                    ok = false;
                    break;
                }

                screen[c] = new Vector3((clip.X / clip.W + 1f) * 0.5f * w, (1f - clip.Y / clip.W) * 0.5f * h, clip.Z / clip.W);
                dist[c] = Vector3.Distance(p, camera.Eye);
            }

            if (!ok)
                continue;

            var area = (screen[1].X - screen[0].X) * (screen[2].Y - screen[0].Y) - (screen[2].X - screen[0].X) * (screen[1].Y - screen[0].Y);
            if (MathF.Abs(area) < 1e-9f)
                continue;

            var x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(screen[0].X, MathF.Min(screen[1].X, screen[2].X))));
            var x1 = Math.Min(w - 1, (int)MathF.Ceiling(MathF.Max(screen[0].X, MathF.Max(screen[1].X, screen[2].X))));
            var y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(screen[0].Y, MathF.Min(screen[1].Y, screen[2].Y))));
            var y1 = Math.Min(h - 1, (int)MathF.Ceiling(MathF.Max(screen[0].Y, MathF.Max(screen[1].Y, screen[2].Y))));
            var na = body.Normals[tris[k]];
            var nb = body.Normals[tris[k + 1]];
            var nc = body.Normals[tris[k + 2]];
            for (var y = y0; y <= y1; y++)
            {
                for (var x = x0; x <= x1; x++)
                {
                    var (px, py) = (x + 0.5f, y + 0.5f);
                    var b0 = ((screen[1].X - px) * (screen[2].Y - py) - (screen[2].X - px) * (screen[1].Y - py)) / area;
                    var b1 = ((screen[2].X - px) * (screen[0].Y - py) - (screen[0].X - px) * (screen[2].Y - py)) / area;
                    var b2 = 1f - b0 - b1;
                    if (b0 < 0f || b1 < 0f || b2 < 0f)
                        continue;

                    // Perspective-correct distance from the camera.
                    var inv = b0 / dist[0] + b1 / dist[1] + b2 / dist[2];
                    var d = 1f / inv;
                    var i = y * w + x;
                    if (d >= near[i])
                        continue;

                    near[i] = d;
                    depth[i] = b0 * screen[0].Z + b1 * screen[1].Z + b2 * screen[2].Z;
                    normal[i] = Vector3.Normalize((na * (b0 / dist[0]) + nb * (b1 / dist[1]) + nc * (b2 / dist[2])) * d);
                }
            }
        }

        // Light like a room's: a warm key from above in front, a cool fill from the side, and some from all round.
        var key = Vector3.Normalize(new Vector3(-0.45f, 0.75f, 0.5f));
        var fill = Vector3.Normalize(new Vector3(0.8f, 0.1f, 0.3f));
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var i = y * w + x;
                Vector3 colour;
                if (near[i] < float.MaxValue)
                {
                    var n = normal[i];
                    var ndc = new Vector2((x + 0.5f) / w * 2f - 1f, 1f - (y + 0.5f) / h * 2f);
                    var ww = Vector4.Transform(new Vector4(ndc, 0.5f, 1f), camera.Inverse);
                    var view = Vector3.Normalize(camera.Eye - new Vector3(ww.X, ww.Y, ww.Z) / ww.W);
                    if (Vector3.Dot(n, view) < 0f)
                        n = -n;
                    var lit = 0.38f + 0.62f * MathF.Max(0f, (Vector3.Dot(n, key) + 0.2f) / 1.2f) + 0.12f * MathF.Max(0f, Vector3.Dot(n, fill));
                    var half = Vector3.Normalize(key + view);
                    var shine = 0.06f * MathF.Pow(MathF.Max(0f, Vector3.Dot(n, half)), 24f);
                    colour = SkinTone * lit * 0.86f + new Vector3(shine);
                }
                else
                {
                    var ndc = new Vector2((x + 0.5f) / w * 2f - 1f, 1f - (y + 0.5f) / h * 2f);
                    var ww = Vector4.Transform(new Vector4(ndc, 0.5f, 1f), camera.Inverse);
                    var dir = Vector3.Normalize(new Vector3(ww.X, ww.Y, ww.Z) / ww.W - camera.Eye);
                    var floor = dir.Y < 0f ? -camera.Eye.Y / dir.Y : float.MaxValue;
                    if (floor < 50f)
                    {
                        var hit = camera.Eye + dir * floor;
                        var check = ((int)MathF.Floor(hit.X * 2f) + (int)MathF.Floor(hit.Z * 2f)) & 1;
                        colour = check == 0 ? new Vector3(0.30f, 0.27f, 0.25f) : new Vector3(0.36f, 0.32f, 0.30f);
                        depth[i] = FluidCamera.Screen(viewProj, hit, out var s) ? s.Z : background;
                    }
                    else
                    {
                        colour = Vector3.Lerp(new Vector3(0.20f, 0.19f, 0.22f), new Vector3(0.10f, 0.09f, 0.11f), y / (float)h);
                    }
                }

                (rgb[i * 3], rgb[i * 3 + 1], rgb[i * 3 + 2]) = (colour.X, colour.Y, colour.Z);
            }
        }

        return new Scene(rgb, depth, camera);
    }

    /// <summary> Triangles of a few models, all as one, with smooth normals. </summary>
    private sealed class BodyMesh
    {
        public Vector3[] Positions = [];
        public Vector3[] Normals = [];
        public int[] Triangles = [];
        public Vector3 Low, High;

        /// <summary> Where the legs meet: the middle of the body between the thighs, a little below the hips. </summary>
        public Vector3 Crotch;

        public static BodyMesh? Load(IReadOnlyList<string> files, out string said)
        {
            var positions = new List<Vector3>();
            var triangles = new List<int>();
            var told = new List<string>();
            foreach (var file in files)
            {
                var model = File.Exists(file) ? MdlGeometry.Parse(File.ReadAllBytes(file), out var why) : null;
                if (model == null)
                {
                    told.Add($"{Path.GetFileName(file)}: not read");
                    continue;
                }

                var before = triangles.Count;
                foreach (var mesh in model.Meshes)
                {
                    var first = positions.Count;
                    positions.AddRange(mesh.Positions);
                    for (var k = 0; k + 2 < mesh.Indices.Length; k += 3)
                    {
                        int a = mesh.Indices[k], b = mesh.Indices[k + 1], c = mesh.Indices[k + 2];
                        if (a < mesh.Positions.Length && b < mesh.Positions.Length && c < mesh.Positions.Length)
                            triangles.AddRange([first + a, first + b, first + c]);
                    }
                }

                told.Add($"{Path.GetFileName(file)}: {(triangles.Count - before) / 3} triangles");
            }

            said = string.Join("; ", told);
            if (triangles.Count == 0)
                return null;

            var body = new BodyMesh { Positions = positions.ToArray(), Triangles = triangles.ToArray() };
            body.Normals = new Vector3[body.Positions.Length];
            for (var k = 0; k + 2 < body.Triangles.Length; k += 3)
            {
                var (a, b, c) = (body.Triangles[k], body.Triangles[k + 1], body.Triangles[k + 2]);
                var face = Vector3.Cross(body.Positions[b] - body.Positions[a], body.Positions[c] - body.Positions[a]);
                body.Normals[a] += face;
                body.Normals[b] += face;
                body.Normals[c] += face;
            }

            // Vertices at the same place (seams between meshes and parts) share one normal, so the skin is smooth across them.
            var shared = new Dictionary<(int, int, int), Vector3>();
            static (int, int, int) Key(Vector3 p) => ((int)MathF.Round(p.X * 4000f), (int)MathF.Round(p.Y * 4000f), (int)MathF.Round(p.Z * 4000f));
            for (var v = 0; v < body.Positions.Length; v++)
            {
                var key = Key(body.Positions[v]);
                shared[key] = shared.TryGetValue(key, out var n) ? n + body.Normals[v] : body.Normals[v];
            }

            for (var v = 0; v < body.Positions.Length; v++)
            {
                var n = shared[Key(body.Positions[v])];
                body.Normals[v] = n.LengthSquared() > 1e-20f ? Vector3.Normalize(n) : Vector3.UnitZ;
            }

            body.Low = new Vector3(float.MaxValue);
            body.High = new Vector3(float.MinValue);
            foreach (var p in body.Positions)
            {
                body.Low = Vector3.Min(body.Low, p);
                body.High = Vector3.Max(body.High, p);
            }

            // The crotch: the lowest skin in the middle of the body, in front, at hip height (below it the thighs are apart).
            var middle = body.Positions.Where(p => MathF.Abs(p.X) < 0.015f && p.Z > 0f && p.Y > 0.7f && p.Y < 1.05f).ToArray();
            var lowest = middle.Length > 0 ? middle.Min(p => p.Y) : 0.85f;
            var lowestZ = middle.Length > 0 ? middle.Where(p => MathF.Abs(p.Y - lowest) < 0.01f).Max(p => p.Z) : 0.08f;
            body.Crotch = new Vector3(0f, lowest + 0.03f, lowestZ);
            return body;
        }
    }

    /// <summary> The body's skin as the cum sim knows skin: points about half a centimetre apart with the way the skin faces, and the triangles to land on. </summary>
    private sealed class BodyWorld : IFluidWorld
    {
        private const float Step = 0.005f, Cell = 0.02f;
        private readonly BodyMesh body;
        private readonly Vector3[] points;
        private readonly Vector3[] normals;
        private readonly Dictionary<(int, int, int), List<int>> pointCells = new();
        private readonly Dictionary<(int, int, int), List<int>> triangleCells = new();
        private readonly Vector3[] faceNormals;

        public int Count => points.Length;

        /// <summary> The skin of a body; with an inset, the skin the drops ride on lies that far inside the drawn body (as the game's estimate can). </summary>
        public BodyWorld(BodyMesh body, float inset = 0f)
        {
            this.body = body;
            var kept = new Dictionary<(int, int, int), (Vector3 At, Vector3 Normal, int Count)>();
            for (var v = 0; v < body.Positions.Length; v++)
            {
                var p = body.Positions[v];
                var key = ((int)MathF.Floor(p.X / Step), (int)MathF.Floor(p.Y / Step), (int)MathF.Floor(p.Z / Step));
                kept[key] = kept.TryGetValue(key, out var k) ? (k.At + p, k.Normal + body.Normals[v], k.Count + 1) : (p, body.Normals[v], 1);
            }

            points = new Vector3[kept.Count];
            normals = new Vector3[kept.Count];
            var i = 0;
            foreach (var k in kept.Values)
            {
                normals[i] = k.Normal.LengthSquared() > 1e-12f ? Vector3.Normalize(k.Normal) : Vector3.UnitZ;
                points[i] = k.At / k.Count - normals[i] * inset;
                var cell = CellOf(points[i]);
                if (!pointCells.TryGetValue(cell, out var list))
                    pointCells[cell] = list = new List<int>();
                list.Add(i);
                i++;
            }

            var tris = body.Triangles;
            faceNormals = new Vector3[tris.Length / 3];
            for (var t = 0; t < tris.Length / 3; t++)
            {
                var (a, b, c) = (body.Positions[tris[t * 3]], body.Positions[tris[t * 3 + 1]], body.Positions[tris[t * 3 + 2]]);
                var face = Vector3.Cross(b - a, c - a);
                faceNormals[t] = face.LengthSquared() > 1e-20f ? Vector3.Normalize(face) : Vector3.UnitZ;
                var low = Vector3.Min(a, Vector3.Min(b, c)) - new Vector3(0.006f);
                var high = Vector3.Max(a, Vector3.Max(b, c)) + new Vector3(0.006f);
                var (l, h) = (CellOf(low), CellOf(high));
                for (var x = l.Item1; x <= h.Item1; x++)
                for (var y = l.Item2; y <= h.Item2; y++)
                for (var z = l.Item3; z <= h.Item3; z++)
                {
                    if (!triangleCells.TryGetValue((x, y, z), out var list))
                        triangleCells[(x, y, z)] = list = new List<int>();
                    list.Add(t);
                }
            }
        }

        private static (int, int, int) CellOf(Vector3 p) => ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Y / Cell), (int)MathF.Floor(p.Z / Cell));

        public bool Hit(Vector3 from, Vector3 to, float radius, int skipBody, out SkinHit hit)
        {
            hit = default;
            if (skipBody == 0)
                return false;

            var surface = radius * FluidSim.SitsOut;
            var (l, h) = (CellOf(Vector3.Min(from, to) - new Vector3(surface)), CellOf(Vector3.Max(from, to) + new Vector3(surface)));
            var best = float.MaxValue;
            var found = -1;
            var tris = body.Triangles;
            var seen = new HashSet<int>();
            var way = to - from;
            for (var x = l.Item1; x <= h.Item1; x++)
            for (var y = l.Item2; y <= h.Item2; y++)
            for (var z = l.Item3; z <= h.Item3; z++)
            {
                if (!triangleCells.TryGetValue((x, y, z), out var list))
                    continue;

                foreach (var t in list)
                {
                    if (!seen.Add(t))
                        continue;

                    // Front side only: a drop meets skin that faces it, at the drop's own radius out from it.
                    var n = faceNormals[t];
                    if (Vector3.Dot(way, n) >= 0f)
                        continue;

                    var a = body.Positions[tris[t * 3]] + n * surface;
                    var b = body.Positions[tris[t * 3 + 1]] + n * surface;
                    var c = body.Positions[tris[t * 3 + 2]] + n * surface;
                    if (!Segment(from, to, a, b, c, out var along) || along >= best)
                        continue;

                    (best, found) = (along, t);
                }
            }

            if (found < 0)
                return false;

            var at = from + way * best - faceNormals[found] * surface;
            var point = Nearest(0, at, 0.03f);
            if (point < 0)
                return false;

            hit = new SkinHit(0, point, at, normals[point]);
            return true;
        }

        /// <summary> Where a segment crosses a triangle, as a share of the segment (Möller-Trumbore). </summary>
        private static bool Segment(Vector3 from, Vector3 to, Vector3 a, Vector3 b, Vector3 c, out float along)
        {
            along = 0f;
            var dir = to - from;
            var e1 = b - a;
            var e2 = c - a;
            var p = Vector3.Cross(dir, e2);
            var det = Vector3.Dot(e1, p);
            if (MathF.Abs(det) < 1e-14f)
                return false;

            var inv = 1f / det;
            var s = from - a;
            var u = Vector3.Dot(s, p) * inv;
            if (u < 0f || u > 1f)
                return false;

            var q = Vector3.Cross(s, e1);
            var v = Vector3.Dot(dir, q) * inv;
            if (v < 0f || u + v > 1f)
                return false;

            along = Vector3.Dot(e2, q) * inv;
            return along >= 0f && along <= 1f;
        }

        public bool SkinAt(int body, int point, out Vector3 at, out Vector3 normal)
        {
            if (body != 0 || point < 0 || point >= points.Length)
            {
                (at, normal) = (Vector3.Zero, Vector3.UnitY);
                return false;
            }

            (at, normal) = (points[point], normals[point]);
            return true;
        }

        public int Nearest(int body, Vector3 at, float within)
        {
            if (body != 0)
                return -1;

            var reach = (int)MathF.Ceiling(within / Cell);
            var (cx, cy, cz) = CellOf(at);
            var best = within * within;
            var found = -1;
            for (var x = cx - reach; x <= cx + reach; x++)
            for (var y = cy - reach; y <= cy + reach; y++)
            for (var z = cz - reach; z <= cz + reach; z++)
            {
                if (!pointCells.TryGetValue((x, y, z), out var list))
                    continue;

                foreach (var p in list)
                {
                    var d = Vector3.DistanceSquared(points[p], at);
                    if (d < best)
                        (best, found) = (d, p);
                }
            }

            return found;
        }

        public int Toward(int body, int point, Vector3 target)
        {
            var found = Nearest(body, target, 0.02f);
            return found >= 0 ? found : point;
        }

        public float FloorUnder(Vector3 at) => 0f;
    }
}
