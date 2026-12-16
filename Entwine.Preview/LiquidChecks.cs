using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using Entwine.Fluid;

namespace Entwine.Preview;

/// <summary>
/// The liquid drawer on Windows' own software Direct3D 11: a made-up picture of a body in front of a floor and a sky, its depth, and a camera like the
/// game's, drawn into as the game's picture is. Checks that drops show where they are, hide behind the body, merge where they touch, and that everything
/// the drawer bound is put back; saves the pictures.
/// </summary>
internal static unsafe partial class LiquidChecks
{
    // The pictures' size: this unless a frame saved in the game is drawn again (at the game's size).
    private static uint Width = 960, Height = 540;
    private const uint FormatRgba = 28, FormatBgra = 87, FormatR32Float = 41;
    private const uint BindShaderResource = 0x8, BindRenderTarget = 0x20;

    [StructLayout(LayoutKind.Sequential)]
    private struct Init
    {
        public void* Data;
        public uint Pitch, Slice;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Mapped
    {
        public byte* Data;
        public uint RowPitch, DepthPitch;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public int Category, Severity, Id;
        public byte* Description;
        public nuint Length;
    }

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(nint adapter, int driverType, nint software, uint flags, uint* levels, uint levelCount, uint sdkVersion, nint* device, uint* level, nint* context);

    private static void** Table(nint o) => *(void***)o;

    private static int passed, failed;

    private static void Check(string name, bool ok)
    {
        if (ok)
        {
            passed++;
            return;
        }

        failed++;
        Console.WriteLine($"FAIL  liquid: {name}");
    }

    /// <summary> One made-up frame: the picture's colours and its depth, from a camera. </summary>
    private sealed record Scene(float[] Rgb, float[] Depth, FluidCameraView Camera);

    public static int Run(string output)
    {
        (passed, failed) = (0, 0);
        Directory.CreateDirectory(output);
        FileLog.Heard += line => Console.WriteLine($"      log: {line}");

        nint device = 0, context = 0;
        uint level = 0xb000, got = 0;
        var debug = D3D11CreateDevice(0, 5, 0, 2, &level, 1, 7, &device, &got, &context) >= 0;
        if (!debug)
        {
            var hr = D3D11CreateDevice(0, 5, 0, 0, &level, 1, 7, &device, &got, &context);
            if (hr < 0)
            {
                Console.WriteLine($"FAIL  liquid: Windows' software Direct3D 11 could not be had (0x{hr:X8})");
                return 1;
            }
        }

        Console.WriteLine($"ok    liquid: software Direct3D 11 {(debug ? "with" : "without")} its checking layer");
        var info = debug ? InfoQueue(device) : 0;

        try
        {
            var eye = new Vector3(0.15f, 1.35f, 1.7f);
            var view = Matrix4x4.CreateLookAt(eye, new Vector3(0f, 1.2f, 0f), Vector3.UnitY);
            const float fov = 0.9f, near = 0.1f;
            var aspect = Width / (float)Height;
            var f = 1f / MathF.Tan(fov / 2f);
            var reversed = view * new Matrix4x4(f / aspect, 0, 0, 0, 0, f, 0, 0, 0, 0, 0, -1, 0, 0, near, 0);
            var standard = view * Matrix4x4.CreatePerspectiveFieldOfView(fov, aspect, near, 100f);

            var pieces = Drops();
            var reversedScene = Build(reversed);
            Save(Path.Combine(output, "liquid-before.png"), reversedScene.Rgb);

            var shown = Frame(device, context, reversedScene, FormatBgra, pieces, 0, info, "reversed depth, behind things hidden", out var counts);
            Save(Path.Combine(output, "liquid-reversed.png"), shown);
            SaveCloseUp(Path.Combine(output, "liquid-closeup.png"), shown, reversedScene.Camera, pieces);
            Judge("reversed depth", reversedScene, shown, pieces, hideBehind: true);
            Check($"the graphics card counted the drops' pixels and the liquid's ({counts.Splat} and {counts.Laid})", counts.Splat > 0 && counts.Laid > 0);

            var top = Frame(device, context, reversedScene, FormatRgba, pieces, 2, info, "drawn over everything", out _);
            Save(Path.Combine(output, "liquid-on-top.png"), top);
            Judge("over everything", reversedScene, top, pieces, hideBehind: false);

            var standardScene = Build(standard);
            var flat = Frame(device, context, standardScene, FormatRgba, pieces, 0, info, "standard depth", out _);
            Save(Path.Combine(output, "liquid-standard.png"), flat);
            Judge("standard depth", standardScene, flat, pieces, hideBehind: true);

            var nothing = Frame(device, context, reversedScene, FormatBgra, [], 0, info, "no drops", out _);
            Check("with no drops the picture is left as it was", Changed(reversedScene.Rgb, nothing) == 0);

            Simulated(device, context, reversedScene, info, output);
            GlueChecks(device, context, reversedScene, info, output);
        }
        finally
        {
            D3D.Release(info);
            D3D.Release(context);
            D3D.Release(device);
        }

        Console.WriteLine($"the liquid drawer, on software Direct3D: {passed} passed, {failed} failed");
        return failed > 0 ? 1 : 0;
    }

    /// <summary>
    /// Glue models on the made-up body: a thin blob of glue is drawn whole when there is more glue far behind it on the same view (the walk along the view
    /// must not step over it), and a drop on the far side of the body is not moved onto its near side.
    /// </summary>
    private static void GlueChecks(nint device, nint context, Scene scene, nint info, string output)
    {
        var eye = scene.Camera.Eye;
        var toward = Vector3.Normalize(new Vector3(0f, 1.2f, 0f) - eye);
        // A flat blob 0.6 m in front of the camera, facing it, the body a metre behind it; and a ball of glue in the air 0.8 m further on the same view,
        // about as big on the screen.
        var at = eye + toward * 0.6f;
        var blob = new FluidPiece
        {
            A = new Vector4(at, 0.02f), B = new Vector4(at, 0.02f), N = new Vector4(-toward, 0.3f), C = new Vector4(0.95f, 0.94f, 0.9f, FluidPieces.OnSkinAllowance),
            D = new Vector4(FluidPiece.Patch, 0f, 0f, 0f),
        };
        var far = eye + toward * 1.4f;
        var ball = new FluidPiece
        {
            A = new Vector4(far, 0.046f), B = new Vector4(far, 0.046f), N = new Vector4(0f, 1f, 0f, 1f), C = new Vector4(0.2f, 0.3f, 1f, FluidPieces.InAirAllowance),
            D = new Vector4(FluidPiece.Ball, 0f, 0f, 0f),
        };

        var alone = Frame(device, context, scene, FormatBgra, [blob], 0, info, "glue models, a thin blob alone", out _, style: FluidRenderer.Styles.Glue);
        var both = Frame(device, context, scene, FormatBgra, [blob, ball], 0, info, "glue models, a thin blob with more glue far behind it", out _, style: FluidRenderer.Styles.Glue);
        Save(Path.Combine(output, "glue-thin-alone.png"), alone);
        Save(Path.Combine(output, "glue-thin-far-behind.png"), both);
        var (shown, apart) = (0, 0);
        for (var p = 0; p < Width * Height; p++)
        {
            var i = p * 3;
            if (MathF.Abs(alone[i] - scene.Rgb[i]) + MathF.Abs(alone[i + 1] - scene.Rgb[i + 1]) + MathF.Abs(alone[i + 2] - scene.Rgb[i + 2]) < 0.03f)
                continue;

            shown++;
            if (MathF.Abs(both[i] - alone[i]) + MathF.Abs(both[i + 1] - alone[i + 1]) + MathF.Abs(both[i + 2] - alone[i + 2]) > 0.03f)
                apart++;
        }

        Console.WriteLine($"      a thin blob: {shown} px, {apart} of them other with more glue far behind it");
        Check($"glue models: a thin blob of glue is drawn whole with more glue far behind it on the same view ({apart} of {shown} px other)", shown > 200 && apart * 20 <= shown);

        // A drop on the back of the body, 3 cm behind its front and facing away: hidden, not moved onto the front.
        var back = new Vector3(0.05f, 1.2f, -0.03f);
        var behind = new FluidPiece
        {
            A = new Vector4(back, 0.03f), B = new Vector4(back, 0.03f), N = new Vector4(0f, 0f, -1f, 0.45f), C = new Vector4(0.95f, 0.94f, 0.9f, FluidPieces.OnSkinAllowance),
            D = new Vector4(FluidPiece.Patch, 0f, 0f, 0f),
        };
        var hidden = Frame(device, context, scene, FormatBgra, [behind], 0, info, "glue models, a drop on the far side", out _, style: FluidRenderer.Styles.Glue);
        var showing = Changed(scene.Rgb, hidden);
        Console.WriteLine($"      a drop on the far side of the body: {showing} px changed");
        Check($"glue models: a drop on the far side of the body is not moved onto its near side ({showing} px changed)", showing <= 5);

        // A drop that landed 2 cm inside the body (the plugin's skin a little off the one drawn) is moved out onto it; a drip hanging under it on a
        // string must come along, not stay hidden inside.
        var inside = new Vector3(-0.1f, 1.3f, -0.02f);
        var holder = new FluidPiece
        {
            A = new Vector4(inside, 0.012f), B = new Vector4(inside, 0.012f), N = new Vector4(0f, 0f, 1f, 0.45f), C = new Vector4(0.95f, 0.94f, 0.9f, FluidPieces.OnSkinAllowance),
            D = new Vector4(FluidPiece.Patch, 0f, 0f, 0f),
        };
        var drip = new FluidPiece
        {
            A = new Vector4(inside - new Vector3(0f, 0.035f, 0f), 0.025f), B = new Vector4(inside - new Vector3(0f, 0.035f, 0f), 0.025f), N = new Vector4(0f, 1f, 0f, 1f),
            C = new Vector4(0.95f, 0.94f, 0.9f, FluidPieces.InAirAllowance), D = new Vector4(FluidPiece.Ball, 0f, 0f, 1f),
        };
        var holderOnly = Changed(scene.Rgb, Frame(device, context, scene, FormatBgra, [holder], 0, info, "glue models, a drop moved onto the body", out _, style: FluidRenderer.Styles.Glue));
        var withDrip = Frame(device, context, scene, FormatBgra, [holder, drip], 0, info, "glue models, a drip hanging on it", out _, style: FluidRenderer.Styles.Glue);
        Save(Path.Combine(output, "glue-drip-moved.png"), withDrip);
        var dripShows = Changed(scene.Rgb, withDrip) - holderOnly;
        Console.WriteLine($"      a drip hanging on a drop moved onto the body: {dripShows} px more than the drop alone");
        Check($"glue models: a drip hanging on a drop moved onto the body comes along ({dripShows} px)", dripShows >= 40);

        // Many small blobs in one place (more than a few hundred to a tile): all drawn, one sheet about as big as fewer bigger blobs make it.
        var away = Vector3.Normalize(new Vector3(0.75f, 0.25f, -3f));
        var right = Vector3.Normalize(Vector3.Cross(away, Vector3.UnitY));
        var up = Vector3.Cross(right, away);
        FluidPiece[] Sheet(int across, float reach)
        {
            var sheet = new FluidPiece[across * across];
            for (var y = 0; y < across; y++)
            for (var x = 0; x < across; x++)
            {
                var on = eye + away * 1.5f + right * (0.06f * (x / (across - 1f) - 0.5f)) + up * (0.06f * (y / (across - 1f) - 0.5f));
                sheet[y * across + x] = new FluidPiece
                {
                    A = new Vector4(on, reach), B = new Vector4(on, reach), N = new Vector4(0f, 1f, 0f, 1f), C = new Vector4(0.95f, 0.94f, 0.9f, FluidPieces.InAirAllowance),
                    D = new Vector4(FluidPiece.Ball, 0f, 0f, 0f),
                };
            }

            return sheet;
        }

        var fewer = Changed(scene.Rgb, Frame(device, context, scene, FormatBgra, Sheet(14, 0.004f), 0, info, "glue models, a sheet of 196 blobs", out _, style: FluidRenderer.Styles.Glue));
        var manyShown = Frame(device, context, scene, FormatBgra, Sheet(30, 0.002f), 0, info, "glue models, a sheet of 900 blobs", out _, style: FluidRenderer.Styles.Glue);
        Save(Path.Combine(output, "glue-many-blobs.png"), manyShown);
        var many = Changed(scene.Rgb, manyShown);
        Console.WriteLine($"      a sheet of glue: {fewer} px from 196 blobs, {many} px from 900 smaller ones");
        Check($"glue models: many small blobs in one place are all drawn ({many} px against {fewer} px from fewer bigger ones)", fewer > 300 && many * 10 >= fewer * 8);

        // A thin run of glue 2 m off, at the game's size of picture: drawn where its surface is, as worked out exactly.
        var (keptWidth, keptHeight) = (Width, Height);
        try
        {
            (Width, Height) = (2560, 1440);
            var big = Build(scene.Camera.ViewProj);
            var mid = eye + away * 2f;
            var run = new FluidPiece
            {
                A = new Vector4(mid - right * 0.05f, 0.0025f), B = new Vector4(mid + right * 0.05f, 0.0025f), N = new Vector4(-away, 0.315f),
                C = new Vector4(0.95f, 0.94f, 0.9f, FluidPieces.OnSkinAllowance), D = new Vector4(FluidPiece.Strip, 0f, 0f, 0f),
            };
            var drawn = Frame(device, context, big, FormatBgra, [run], 0, info, "glue models, a thin run 2 m off", out _, style: FluidRenderer.Styles.Glue);
            Save(Path.Combine(output, "glue-thin-run-2m.png"), drawn);
            var (expected, hit, extra) = AgainstExact(big, drawn, run);
            Console.WriteLine($"      a thin run 2 m off: {hit} of {expected} px its surface covers drawn, {extra} drawn beside it");
            Check($"glue models: a thin run 2 m off is drawn where its surface is ({hit} of {expected} px, {extra} beside it)", expected > 100 && hit * 10 >= expected * 9 && extra * 10 <= expected);
        }
        finally
        {
            (Width, Height) = (keptWidth, keptHeight);
        }
    }

    /// <summary>
    /// Where one glue piece alone shows, worked out on the CPU in double precision (the pixels whose view comes inside its surface), against a picture
    /// drawn of it: how many pixels it covers, how many of them were drawn, and how many were drawn beside it.
    /// </summary>
    private static (int Expected, int Hit, int Extra) AgainstExact(Scene scene, float[] drawn, FluidPiece p)
    {
        static (double X, double Y, double Z) D(Vector3 v) => (v.X, v.Y, v.Z);
        static (double X, double Y, double Z) Add((double X, double Y, double Z) a, (double X, double Y, double Z) b) => (a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        static (double X, double Y, double Z) Sub((double X, double Y, double Z) a, (double X, double Y, double Z) b) => (a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        static (double X, double Y, double Z) Mul((double X, double Y, double Z) a, double k) => (a.X * k, a.Y * k, a.Z * k);
        static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        var camera = scene.Camera;
        var landed = p.D.X > 1.5f;
        var n = D(Vector3.Normalize(new Vector3(p.N.X, p.N.Y, p.N.Z)));
        var f = landed ? Math.Clamp((double)p.N.W, 0.15, 1.0) : 1.0;
        var lift = landed ? Mul(n, 0.2 * f * p.A.W) : (0.0, 0.0, 0.0);
        var a = Add(D(new Vector3(p.A.X, p.A.Y, p.A.Z)), lift);
        var ab = Sub(Add(D(new Vector3(p.B.X, p.B.Y, p.B.Z)), lift), a);
        var ll = Dot(ab, ab);
        var squash = 1.0 / (f * f) - 1.0;
        var eye = D(camera.Eye);
        // The surface stands where the strength, (1 - x^2)^3, reaches the glue's iso.
        var inside = 1.0 - Math.Cbrt(FluidRenderer.GlueIso);

        double X2((double X, double Y, double Z) q)
        {
            var u = ll > 1e-18 ? Math.Clamp(Dot(Sub(q, a), ab) / ll, 0.0, 1.0) : 0.0;
            var d = Sub(q, Add(a, Mul(ab, u)));
            var r = p.A.W + (p.B.W - p.A.W) * u;
            var dn = Dot(d, n);
            return (Dot(d, d) + dn * dn * squash) / (r * r);
        }

        var (x0, y0, x1, y1) = ((int)Width, (int)Height, 0, 0);
        foreach (var end in (ReadOnlySpan<Vector3>)[new Vector3(p.A.X, p.A.Y, p.A.Z), new Vector3(p.B.X, p.B.Y, p.B.Z)])
        {
            if (!FluidCamera.Screen(camera.ViewProj, end, out var ndc))
                continue;

            var (px, py) = ((int)((ndc.X + 1f) * 0.5f * Width), (int)((1f - ndc.Y) * 0.5f * Height));
            (x0, y0, x1, y1) = (Math.Min(x0, px - 12), Math.Min(y0, py - 12), Math.Max(x1, px + 12), Math.Max(y1, py + 12));
        }

        var mid = Mul(Add(Add(a, a), ab), 0.5);
        var middle = Math.Sqrt(Dot(Sub(mid, eye), Sub(mid, eye)));
        var reach = Math.Sqrt(ll) * 0.5 + Math.Max(p.A.W, p.B.W) * 1.3;
        var (expected, hit, extra) = (0, 0, 0);
        for (var y = Math.Max(y0, 0); y <= Math.Min(y1, (int)Height - 1); y++)
        for (var x = Math.Max(x0, 0); x <= Math.Min(x1, (int)Width - 1); x++)
        {
            var nx = (x + 0.5) / Width * 2.0 - 1.0;
            var ny = 1.0 - (y + 0.5) / Height * 2.0;
            var m = camera.Inverse;
            var wx = nx * m.M11 + ny * m.M21 + 0.5 * m.M31 + m.M41;
            var wy = nx * m.M12 + ny * m.M22 + 0.5 * m.M32 + m.M42;
            var wz = nx * m.M13 + ny * m.M23 + 0.5 * m.M33 + m.M43;
            var ww = nx * m.M14 + ny * m.M24 + 0.5 * m.M34 + m.M44;
            var dir = Sub((wx / ww, wy / ww, wz / ww), eye);
            dir = Mul(dir, 1.0 / Math.Sqrt(Dot(dir, dir)));
            var least = double.MaxValue;
            for (var s = 0; s <= 4000; s++)
                least = Math.Min(least, X2(Add(eye, Mul(dir, middle - reach + 2 * reach * s / 4000.0))));

            var covers = least < inside;
            var i = (y * (int)Width + x) * 3;
            var shown = MathF.Abs(drawn[i] - scene.Rgb[i]) + MathF.Abs(drawn[i + 1] - scene.Rgb[i + 1]) + MathF.Abs(drawn[i + 2] - scene.Rgb[i + 2]) >= 0.03f;
            expected += covers ? 1 : 0;
            hit += covers && shown ? 1 : 0;
            extra += !covers && shown ? 1 : 0;
        }

        return (expected, hit, extra);
    }

    /// <summary> The made-up body as skin the cum sim can land on: points every half centimetre on its front, facing the camera, and a floor at 0. </summary>
    private sealed class Slab : IFluidWorld
    {
        private const float Left = -0.35f, Right = 0.35f, Bottom = 0.5f, Top = 1.9f, Step = 0.005f;
        private static readonly int Across = (int)MathF.Round((Right - Left) / Step) + 1, Up = (int)MathF.Round((Top - Bottom) / Step) + 1;

        private static Vector3 PointAt(int p) => new(Left + p % Across * Step, Bottom + p / Across * Step, 0f);

        public static int PointNear(float x, float y)
        {
            var ix = Math.Clamp((int)MathF.Round((x - Left) / Step), 0, Across - 1);
            var iy = Math.Clamp((int)MathF.Round((y - Bottom) / Step), 0, Up - 1);
            return ix + iy * Across;
        }

        public bool Hit(Vector3 from, Vector3 to, float radius, int skipBody, out SkinHit hit)
        {
            hit = default;
            var surface = radius * FluidSim.SitsOut;
            if (skipBody == 0 || !(from.Z > surface && to.Z <= surface))
                return false;

            var p = from + (to - from) * ((from.Z - surface) / (from.Z - to.Z));
            if (p.X < Left || p.X > Right || p.Y < Bottom || p.Y > Top)
                return false;

            hit = new SkinHit(0, PointNear(p.X, p.Y), new Vector3(p.X, p.Y, 0f), Vector3.UnitZ);
            return true;
        }

        public bool SkinAt(int body, int point, out Vector3 at, out Vector3 normal)
        {
            (at, normal) = (PointAt(Math.Max(point, 0)), Vector3.UnitZ);
            return body == 0 && point >= 0 && point < Across * Up;
        }

        public int Nearest(int body, Vector3 at, float within)
        {
            var p = PointNear(at.X, at.Y);
            return body == 0 && Vector3.Distance(PointAt(p), at) <= within ? p : -1;
        }

        public int Toward(int body, int point, Vector3 target) => PointNear(target.X, target.Y);

        public float FloorUnder(Vector3 at) => 0f;
    }

    /// <summary>
    /// The cum sim itself on the made-up body: a shot from in front (a rope of drops) and a leak round an opening, run at 60 frames a second, drawn at three
    /// moments. Landed cum should read as patches and runs: far fewer separate spots than drops.
    /// </summary>
    private static void Simulated(nint device, nint context, Scene scene, nint info, string output)
    {
        var sim = new FluidSim(new Slab(), 3000);
        var random = new Random(7);
        var shapes = new FluidPieces();
        bool[] shown = [true, true];
        Vector3[] colours = [new(0.95f, 0.94f, 0.9f), new(0.95f, 0.94f, 0.9f)];
        const float dt = 1f / 60f;
        var tip = new Vector3(0.04f, 1.02f, 0.30f);
        var way = Vector3.Normalize(new Vector3(-0.06f, 0.32f, -1f));
        var opening = new Vector2(-0.02f, 0.92f);
        int last = -1, lastGeneration = 0;
        var carry = 0f;
        var seep = 0f;
        float[] moments = [0.16f, 0.8f, 3f];
        string[] names = ["liquid-sim-shot.png", "liquid-sim-landed.png", "liquid-sim-later.png"];
        var next = 0;
        for (var frame = 0; next < moments.Length; frame++)
        {
            var time = frame * dt;
            if (time < 0.24f)
            {
                carry += 420f * dt;
                for (; carry >= 1f; carry -= 1f)
                {
                    var linkTo = sim.Alive(last, lastGeneration) && sim.State[last] == DropState.Air ? last : -1;
                    var jitter = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * 0.05f;
                    last = sim.Emit(tip, way * 2.2f * (1f - 0.3f * time / 0.24f) + jitter, 0.0035f * (0.8f + 0.4f * (float)random.NextDouble()), 0, 120f, linkTo, -1, 0f);
                    lastGeneration = last >= 0 ? sim.Generation[last] : 0;
                }
            }

            if (time < 1.2f)
            {
                seep += 50f * dt;
                for (; seep >= 1f; seep -= 1f)
                {
                    var angle = (float)random.NextDouble() * MathF.Tau;
                    var reach = 0.006f + 0.010f * (float)random.NextDouble();
                    var point = Slab.PointNear(opening.X + MathF.Cos(angle) * reach, opening.Y + MathF.Sin(angle) * reach - 0.006f);
                    sim.Place(0, point, 0.0032f * (0.9f + 0.4f * (float)random.NextDouble()), 0, 120f);
                }
            }

            sim.Step(dt, 0.5f, 0.5f);
            if (time + dt * 0.5f < moments[next])
                continue;

            var count = shapes.Gather(sim, shown, colours);
            var pieces = shapes.Pieces.AsSpan(0, count).ToArray();
            var shownNow = Frame(device, context, scene, FormatBgra, pieces, 0, info, $"the cum sim at {moments[next]:F2} s", out _);
            Save(Path.Combine(output, names[next]), shownNow);
            SaveCloseUp(Path.Combine(output, names[next].Replace(".png", "-closeup.png")), shownNow, scene.Camera, pieces);
            var spots = Spots(scene.Rgb, shownNow);
            var landed = sim.OnSkin + sim.OnFloor;
            Console.WriteLine($"      the cum sim at {moments[next]:F2} s: {sim.Flying} flying, {sim.OnSkin} on skin, {sim.OnFloor} on the floor; {count} shapes; {spots} separate spots");
            if (next > 0)
                Check($"the cum sim at {moments[next]:F2} s: landed cum is a few patches and runs, not spots ({spots} spots, {landed} landed drops after touching ones ran together)", landed >= 5 && spots <= 4);
            next++;
        }
    }

    /// <summary> How many separate spots the liquid makes: patches of changed pixels that do not touch. </summary>
    private static int Spots(float[] before, float[] after)
    {
        var size = (int)(Width * Height);
        var changed = new bool[size];
        for (var p = 0; p < size; p++)
            changed[p] = MathF.Abs(before[p * 3] - after[p * 3]) + MathF.Abs(before[p * 3 + 1] - after[p * 3 + 1]) + MathF.Abs(before[p * 3 + 2] - after[p * 3 + 2]) > 0.06f;

        var spots = 0;
        var stack = new Stack<int>();
        for (var p = 0; p < size; p++)
        {
            if (!changed[p])
                continue;

            spots++;
            changed[p] = false;
            stack.Push(p);
            while (stack.Count > 0)
            {
                var q = stack.Pop();
                var (x, y) = (q % (int)Width, q / (int)Width);
                foreach (var (nx, ny) in (ReadOnlySpan<(int, int)>)[(x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)])
                {
                    if (nx < 0 || ny < 0 || nx >= Width || ny >= Height || !changed[ny * (int)Width + nx])
                        continue;

                    changed[ny * (int)Width + nx] = false;
                    stack.Push(ny * (int)Width + nx);
                }
            }
        }

        return spots;
    }

    /// <summary> The drops: one in front of the body, one behind it, one against the sky, a string, a coat on the body, a pool on the floor, a cluster. </summary>
    private static FluidPiece[] Drops()
    {
        var white = new Vector4(0.95f, 0.94f, 0.9f, FluidPieces.InAirAllowance);
        FluidPiece Ball(Vector3 at, float r) =>
            new() { A = new Vector4(at, r), B = new Vector4(at, r), N = new Vector4(0f, 1f, 0f, 0f), C = white, D = new Vector4(FluidPiece.Ball, 0f, 0f, 0f) };
        FluidPiece Patch(Vector3 at, float r, Vector3 normal, float high, float allowance) => new()
        {
            A = new Vector4(at, r), B = new Vector4(at, r), N = new Vector4(normal, 0f), C = new Vector4(0.95f, 0.94f, 0.9f, allowance),
            D = new Vector4(FluidPiece.Patch, high, 0f, 0f),
        };

        var list = new List<FluidPiece>
        {
            Ball(new Vector3(0.08f, 1.25f, 0.02f), 0.018f),
            Ball(new Vector3(-0.05f, 1.10f, -0.10f), 0.02f),
            Ball(new Vector3(0.55f, 1.75f, 0.30f), 0.02f),
            new() { A = new Vector4(0.20f, 1.50f, 0.06f, 0.007f), B = new Vector4(0.20f, 1.38f, 0.06f, 0.007f), N = new Vector4(0f, 1f, 0f, 0f), C = white, D = new Vector4(FluidPiece.Rod, 0f, 0f, 0f) },
            Patch(new Vector3(-0.18f, 1.55f, 0.004f), 0.03f, Vector3.UnitZ, 0.002f, FluidPieces.OnSkinAllowance),
            Patch(new Vector3(0.80f, 0.002f, -1.20f), 0.08f, Vector3.UnitY, 0.002f, FluidPieces.OnFloorAllowance),
        };

        for (var i = 0; i < 8; i++)
        {
            var a = i * MathF.PI / 4f;
            list.Add(Ball(new Vector3(MathF.Cos(a) * 0.009f, 0.95f + MathF.Sin(a) * 0.009f, 0.03f), 0.012f));
        }

        return list.ToArray();
    }

    /// <summary> A body standing at z 0 (a slab from x -0.35 to 0.35, y 0.5 to 1.9), a floor at y 0, and sky; its colours and depth seen through a camera. </summary>
    private static Scene Build(in Matrix4x4 viewProj)
    {
        if (!FluidCamera.From(viewProj, out var camera))
            throw new InvalidOperationException("the made-up camera did not work out");

        var rgb = new float[Width * Height * 3];
        var depth = new float[Width * Height];
        var background = camera.Reversed ? 0f : 1f;
        var light = Vector3.Normalize(new Vector3(0.4f, 0.8f, 0.6f));
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var ndc = new Vector2((x + 0.5f) / Width * 2f - 1f, 1f - (y + 0.5f) / Height * 2f);
                var w = Vector4.Transform(new Vector4(ndc, 0.5f, 1f), camera.Inverse);
                var dir = Vector3.Normalize(new Vector3(w.X, w.Y, w.Z) / w.W - camera.Eye);
                var best = float.MaxValue;
                Vector3 colour;
                var i = (y * (int)Width + x) * 3;
                if (dir.Z < 0f)
                {
                    var t = -camera.Eye.Z / dir.Z;
                    var hit = camera.Eye + dir * t;
                    if (MathF.Abs(hit.X) <= 0.35f && hit.Y is >= 0.5f and <= 1.9f)
                        best = t;
                }

                var floor = dir.Y < 0f ? -camera.Eye.Y / dir.Y : float.MaxValue;
                if (floor < best)
                {
                    var hit = camera.Eye + dir * floor;
                    var check = ((int)MathF.Floor(hit.X * 2f) + (int)MathF.Floor(hit.Z * 2f)) & 1;
                    colour = check == 0 ? new Vector3(0.30f, 0.29f, 0.33f) : new Vector3(0.38f, 0.36f, 0.40f);
                    best = floor;
                }
                else if (best < float.MaxValue)
                {
                    var shade = 0.55f + 0.45f * MathF.Max(0f, Vector3.Dot(Vector3.UnitZ, light));
                    var stripe = 0.92f + 0.08f * MathF.Sin((camera.Eye + dir * best).Y * 60f);
                    colour = new Vector3(0.62f, 0.30f, 0.28f) * shade * stripe;
                }
                else
                {
                    colour = Vector3.Lerp(new Vector3(0.10f, 0.10f, 0.18f), new Vector3(0.28f, 0.22f, 0.38f), y / (float)Height);
                }

                (rgb[i], rgb[i + 1], rgb[i + 2]) = (colour.X, colour.Y, colour.Z);
                depth[y * (int)Width + x] = best < float.MaxValue && FluidCamera.Screen(viewProj, camera.Eye + dir * best, out var at) ? at.Z : background;
            }
        }

        return new Scene(rgb, depth, camera);
    }

    /// <summary> Draws the drops into the made-up picture a few frames running (so the pixel counts come back), and reads the last back. </summary>
    private static float[] Frame(nint device, nint context, Scene scene, uint format, FluidPiece[] pieces, int depthMode, nint info, string what, out (long Splat, long Laid) counts,
        FluidCameraView? readFirst = null, bool withSecond = true, FluidCameraView? second = null, FluidRenderer.Look? lookAs = null, int blankFrom = -1,
        FluidRenderer.Styles style = FluidRenderer.Styles.Liquid)
    {
        var bytes = new byte[Width * Height * 4];
        for (var p = 0; p < Width * Height; p++)
        {
            byte B(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
            var (r, g, b) = (B(scene.Rgb[p * 3]), B(scene.Rgb[p * 3 + 1]), B(scene.Rgb[p * 3 + 2]));
            (bytes[p * 4], bytes[p * 4 + 1], bytes[p * 4 + 2], bytes[p * 4 + 3]) = format == FormatBgra ? (b, g, r, (byte)255) : (r, g, b, (byte)255);
        }

        nint original, picture, depth, depthView, staging, dummy, dummyView;
        fixed (byte* data = bytes)
        {
            original = Texture(device, format, BindShaderResource, data, Width * 4);
            picture = Texture(device, format, BindShaderResource | BindRenderTarget, data, Width * 4);
        }

        fixed (float* data = scene.Depth)
            depth = Texture(device, FormatR32Float, BindShaderResource, data, Width * 4);
        depthView = D3D.CreateShaderResourceView(device, depth, null);
        staging = Texture(device, format, 0, null, 0, usage: 3, cpu: 0x20000);
        dummy = Texture(device, FormatRgba, BindRenderTarget, null, 0);
        dummyView = D3D.CreateRenderTargetView(device, dummy, null);

        var renderer = new FluidRenderer { DepthMode = depthMode, Style = style };
        var target = new FluidTarget
        {
            Picture = picture, DepthView = depthView, DepthWidth = Width, DepthHeight = Height, Camera = readFirst ?? scene.Camera, DepthUsable = scene.Camera.DepthSane,
            Second = second ?? scene.Camera, HasSecond = second != null || (readFirst != null && withSecond),
        };
        var look = lookAs ?? new FluidRenderer.Look(900f + 1600f * 0.5f, 0.35f, 90f, 0.35f);
        try
        {
            // What the game or Dalamud had bound: the drawer must leave it so.
            D3D.OMSetRenderTargets(context, [dummyView], 0);
            var before = new D3D.Viewport { X = 10, Y = 20, Width = 300, Height = 200, MaxDepth = 1f };
            D3D.RSSetViewport(context, before);

            // From blankFrom on, a depth that holds nothing of the scene (as the game's does now and then for a frame).
            nint blank = 0, blankView = 0;
            if (blankFrom >= 0)
            {
                var empty = new float[Width * Height];
                Array.Fill(empty, scene.Camera.Reversed ? 0f : 1f);
                fixed (float* data = empty)
                    blank = Texture(device, FormatR32Float, BindShaderResource, data, Width * 4);
                blankView = D3D.CreateShaderResourceView(device, blank, null);
            }

            var drew = true;
            for (var frame = 0; frame < 5; frame++)
            {
                // A frame of the game takes a while: by the last one the graphics card has finished the earlier ones, and their pixel counts can be read.
                if (frame == 4)
                    System.Threading.Thread.Sleep(400);
                D3D.CopyResource(context, picture, original);
                target.DepthView = blankFrom >= 0 && frame >= blankFrom ? blankView : depthView;
                drew &= renderer.Render(device, target, pieces, look);
                Flush(context);
            }

            D3D.ReleaseAll([blankView, blank]);

            Check($"{what}: the drawer drew ({renderer.Failure ?? renderer.Skipped ?? renderer.Status})", drew && renderer.Failure == null);

            nint bound = 0;
            ((delegate* unmanaged<nint, uint, nint*, nint*, void>)Table(context)[89])(context, 1, &bound, null);
            var after = default(D3D.Viewport);
            var viewports = 1u;
            ((delegate* unmanaged<nint, uint*, D3D.Viewport*, void>)Table(context)[95])(context, &viewports, &after);
            Check($"{what}: the render target and the viewport bound before are bound again after", bound == dummyView && after.X == before.X && after.Width == before.Width && after.Height == before.Height);
            D3D.Release(bound);

            counts = (renderer.SplatPixels, renderer.LaidPixels);
            Messages(info, what);
            return ReadBack(context, picture, staging, format);
        }
        finally
        {
            renderer.Dispose();
            D3D.ReleaseAll([original, picture, depthView, depth, staging, dummyView, dummy]);
        }
    }

    /// <summary> What the picture shows where each drop is, against the picture before. </summary>
    private static void Judge(string what, Scene scene, float[] shown, FluidPiece[] pieces, bool hideBehind)
    {
        float At(Vector3 point)
        {
            if (!FluidCamera.Screen(scene.Camera.ViewProj, point, out var ndc))
                return -1f;

            var x = (int)((ndc.X + 1f) * 0.5f * Width);
            var y = (int)((1f - ndc.Y) * 0.5f * Height);
            if (x < 0 || y < 0 || x >= Width || y >= Height)
                return -1f;

            var i = (y * (int)Width + x) * 3;
            return MathF.Sqrt(Sq(shown[i] - scene.Rgb[i]) + Sq(shown[i + 1] - scene.Rgb[i + 1]) + Sq(shown[i + 2] - scene.Rgb[i + 2]));
        }

        static float Sq(float v) => v * v;
        Vector3 Mid(int k) => (new Vector3(pieces[k].A.X, pieces[k].A.Y, pieces[k].A.Z) + new Vector3(pieces[k].B.X, pieces[k].B.Y, pieces[k].B.Z)) * 0.5f;

        var front = At(Mid(0));
        var behind = At(Mid(1));
        var sky = At(Mid(2));
        Check($"{what}: a drop in front of the body shows ({front:F2})", front > 0.12f);
        Check(hideBehind ? $"{what}: a drop behind the body is hidden ({behind:F2})" : $"{what}: a drop behind the body shows through it ({behind:F2})",
            hideBehind ? behind is >= 0f and < 0.03f : behind > 0.12f);
        Check($"{what}: a drop against the sky shows ({sky:F2})", sky > 0.12f);
        Check($"{what}: a string of liquid shows ({At(Mid(3)):F2})", At(Mid(3)) > 0.08f);
        Check($"{what}: a coat on the body shows ({At(Mid(4)):F2})", At(Mid(4)) > 0.08f);
        Check($"{what}: a pool on the floor shows ({At(Mid(5)):F2})", At(Mid(5)) > 0.08f);
        Check($"{what}: a cluster of drops that touch shows as one ({At(new Vector3(0f, 0.95f, 0.03f)):F2})", At(new Vector3(0f, 0.95f, 0.03f)) > 0.08f);

        var changed = Changed(scene.Rgb, shown);
        Check($"{what}: only around the drops is anything changed ({changed} of {Width * Height} pixels)", changed > 200 && changed < (int)(Width * Height / 40));
        var corner = MathF.Abs(shown[0] - scene.Rgb[0]) + MathF.Abs(shown[(Width * Height - 1) * 3] - scene.Rgb[(Width * Height - 1) * 3]);
        Check($"{what}: the corners are left as they were", corner < 0.01f);
    }

    private static int Changed(float[] before, float[] after)
    {
        var count = 0;
        for (var p = 0; p < Width * Height; p++)
        {
            if (MathF.Abs(before[p * 3] - after[p * 3]) + MathF.Abs(before[p * 3 + 1] - after[p * 3 + 1]) + MathF.Abs(before[p * 3 + 2] - after[p * 3 + 2]) > 0.02f)
                count++;
        }

        return count;
    }

    private static nint Texture(nint device, uint format, uint bind, void* data, uint pitch, uint usage = 0, uint cpu = 0)
    {
        var desc = new D3D.Texture2DDesc { Width = Width, Height = Height, MipLevels = 1, ArraySize = 1, Format = format, SampleCount = 1, Usage = usage, BindFlags = bind, CpuAccess = cpu };
        var init = new Init { Data = data, Pitch = pitch };
        nint texture = 0;
        var hr = ((delegate* unmanaged<nint, D3D.Texture2DDesc*, Init*, nint*, int>)Table(device)[5])(device, &desc, data == null ? null : &init, &texture);
        return hr >= 0 ? texture : throw new InvalidOperationException($"a made-up texture could not be made (0x{hr:X8})");
    }

    private static void Flush(nint context) => ((delegate* unmanaged<nint, void>)Table(context)[111])(context);

    private static float[] ReadBack(nint context, nint picture, nint staging, uint format)
    {
        D3D.CopyResource(context, staging, picture);
        Mapped mapped;
        var hr = ((delegate* unmanaged<nint, nint, uint, uint, uint, Mapped*, int>)Table(context)[14])(context, staging, 0, 1, 0, &mapped);
        if (hr < 0)
            throw new InvalidOperationException($"the picture could not be read back (0x{hr:X8})");

        var rgb = new float[Width * Height * 3];
        for (var y = 0; y < Height; y++)
        {
            var row = mapped.Data + y * mapped.RowPitch;
            for (var x = 0; x < Width; x++)
            {
                var (a, b, c) = (row[x * 4], row[x * 4 + 1], row[x * 4 + 2]);
                var i = (y * (int)Width + x) * 3;
                (rgb[i], rgb[i + 1], rgb[i + 2]) = format == FormatBgra ? (c / 255f, b / 255f, a / 255f) : (a / 255f, b / 255f, c / 255f);
            }
        }

        D3D.Unmap(context, staging);
        return rgb;
    }

    private static void Save(string path, float[] rgb)
    {
        var bytes = new byte[Width * Height * 4];
        for (var p = 0; p < Width * Height; p++)
        {
            for (var k = 0; k < 3; k++)
                bytes[p * 4 + k] = (byte)Math.Clamp((int)MathF.Round(rgb[p * 3 + k] * 255f), 0, 255);
            bytes[p * 4 + 3] = 255;
        }

        Png.Save(path, (int)Width, (int)Height, bytes);
        Console.WriteLine(path);
    }

    /// <summary> The drops on the body, three times as large, to see how the liquid looks. </summary>
    private static void SaveCloseUp(string path, float[] rgb, FluidCameraView camera, FluidPiece[] pieces)
    {
        FluidCamera.Screen(camera.ViewProj, new Vector3(0.02f, 1.2f, 0.02f), out var middle);
        var (cx, cy) = ((int)((middle.X + 1f) * 0.5f * Width), (int)((1f - middle.Y) * 0.5f * Height));
        const int half = 110, times = 3;
        var size = half * 2 * times;
        var bytes = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var sx = Math.Clamp(cx - half + x / times, 0, (int)Width - 1);
                var sy = Math.Clamp(cy - half + y / times, 0, (int)Height - 1);
                var i = (sy * (int)Width + sx) * 3;
                for (var k = 0; k < 3; k++)
                    bytes[(y * size + x) * 4 + k] = (byte)Math.Clamp((int)MathF.Round(rgb[i + k] * 255f), 0, 255);
                bytes[(y * size + x) * 4 + 3] = 255;
            }
        }

        Png.Save(path, size, size, bytes);
        Console.WriteLine(path);
    }

    /// <summary> The checking layer's own messages, if it is there: errors fail, warnings are shown. </summary>
    private static nint InfoQueue(nint device)
    {
        var guid = new Guid("6543dbb6-1b48-42f5-ab82-e97ec74326f6");
        nint queue = 0;
        return ((delegate* unmanaged<nint, Guid*, nint*, int>)Table(device)[0])(device, &guid, &queue) >= 0 ? queue : 0;
    }

    private static void Messages(nint queue, string what)
    {
        if (queue == 0)
            return;

        var count = ((delegate* unmanaged<nint, ulong>)Table(queue)[8])(queue);
        var errors = new List<string>();
        for (ulong i = 0; i < count; i++)
        {
            nuint length = 0;
            ((delegate* unmanaged<nint, ulong, Message*, nuint*, int>)Table(queue)[5])(queue, i, null, &length);
            var buffer = (Message*)NativeMemory.Alloc(length);
            try
            {
                if (((delegate* unmanaged<nint, ulong, Message*, nuint*, int>)Table(queue)[5])(queue, i, buffer, &length) < 0)
                    continue;

                var text = Marshal.PtrToStringAnsi((nint)buffer->Description, (int)Math.Max(0, (long)buffer->Length - 1)) ?? string.Empty;
                if (buffer->Severity <= 1)
                    errors.Add(text);
                else if (buffer->Severity == 2)
                    Console.WriteLine($"      checking layer, warning: {text}");
            }
            finally
            {
                NativeMemory.Free(buffer);
            }
        }

        ((delegate* unmanaged<nint, void>)Table(queue)[4])(queue);
        foreach (var error in errors.Distinct())
            Console.WriteLine($"      checking layer, error: {error}");
        Check($"{what}: the checking layer found no errors ({errors.Count})", errors.Count == 0);
    }
}
