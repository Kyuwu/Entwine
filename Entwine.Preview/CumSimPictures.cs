using System;
using System.Globalization;
using System.IO;
using System.Numerics;
using Entwine.Cum;
using Entwine.Tests;

namespace Entwine.Preview;

/// <summary>
/// "cum-sim": runs the cum simulation on a made-up body and draws what it poses, with the real cum model's pieces placed as the stand-ins would place them,
/// into PNGs at a few moments: front and side of the whole body, a close look at the chest and belly from the front, and the floor from above. Runs: a
/// climax from half a metre in front of her, a climax inside her, pulled out after, the same pulled out fast, and a climax in her mouth, pulled out (it
/// leaks, strings, spills and is swallowed) and once more spat out.
/// </summary>
internal static class CumSimPictures
{
    private const ulong Her = 0xA11CE, Him = 0xB0B;
    private const float Frame = 1f / 60f;

    private static readonly Vector3 Skin = new(0.86f, 0.66f, 0.56f), Back = new(0.13f, 0.13f, 0.15f), FloorColour = new(0.32f, 0.31f, 0.3f);

    public static int Run(string folder)
    {
        Directory.CreateDirectory(folder);
        var meshes = CumModelWriter.Build();
        Outside(folder, meshes);
        Inside(folder, meshes);
        FastPull(folder, meshes);
        Mouth(folder, meshes, spit: false);
        Mouth(folder, meshes, spit: true);
        Console.WriteLine($"cum-sim: pictures in {folder} (each: front, side, a close look at her front, the floor from above)");
        return 0;
    }

    private static (CumTestWorld World, CumTestBody Her, CumTestBody Him, CumSim Sim) Scene()
    {
        var world = new CumTestWorld();
        var her = world.Add(new CumTestBody(Her, Vector3.Zero, 0f));
        (her.HasOpening, her.Opening, her.OpeningOut) = (true, new Vector3(0f, 0.822f, 0.104f), Vector3.Normalize(new Vector3(0f, -0.6f, 0.8f)));
        var him = world.Add(new CumTestBody(Him, new Vector3(0f, 0.95f, 0.5f), new Vector3(0f, 0.3f, -1f)));
        var sim = new CumSim(world) { Note = line => Console.WriteLine("  " + line) };
        sim.SetLook(Him, CumLook.Usual, own: true);
        return (world, her, him, sim);
    }

    private static void Outside(string folder, CumModelWriter.Mesh[] meshes)
    {
        var (world, her, him, sim) = Scene();
        using var _ = world;
        float[] moments = [0.2f, 0.5f, 1f, 2f, 4f, 10f];
        var next = 0;
        var pulse = 0;
        var start = sim.Now;
        while (next < moments.Length)
        {
            var t = (float)(sim.Now - start);
            if (pulse < Deform.Climax.Pulses && t >= Deform.Climax.PulseAt[pulse] - Deform.Climax.PulseAt[0])
            {
                var shot = sim.Shoot(Him, him.Tip, him.TipWay, Deform.Climax.PulseStrengths[pulse], 4242u + (uint)pulse);
                Console.WriteLine($"  pulse {pulse + 1} at {t:F2} s, strength {Deform.Climax.PulseStrengths[pulse]:F2}: {shot.Ropes} rope, {shot.Drops} drops");
                pulse++;
            }

            if (t >= moments[next])
            {
                Draw(Path.Combine(folder, $"cum-sim-outside-{moments[next].ToString("00.0", CultureInfo.InvariantCulture)}s.png"), world, her, sim, meshes, Chest);
                next++;
            }

            world.Frame();
            sim.Step(Frame, new Vector3(0f, 1.4f, 2.5f));
        }

        Console.WriteLine($"  outside: {sim.Counts.Ropes} ropes, {sim.Counts.Drops} drops, {sim.Counts.Splats} splats on her, {sim.Counts.FloorSplats} on the floor, {sim.Counts.Dripped} drips from the tip");
    }

    private static void Inside(string folder, CumModelWriter.Mesh[] meshes)
    {
        var (world, her, him, sim) = Scene();
        using var _ = world;
        her.Depth = 0.05f;
        him.Tip = her.ToWorld(her.Opening);
        for (var k = 0; k < Deform.Climax.Pulses; k++)
        {
            sim.Fill(Her, 0, Deform.Climax.PulseStrengths[k], Him, 5150 + k);
            for (var f = 0; f < 36; f++)
            {
                world.Frame();
                sim.Step(Frame, new Vector3(0f, 1.4f, 2.5f));
            }
        }

        for (var f = 0; f < 300; f++)
        {
            world.Frame();
            sim.Step(Frame, new Vector3(0f, 1.4f, 2.5f));
        }

        her.Depth = 0f;
        var way = her.DirectionToWorld(her.OpeningOut);
        float[] moments = [0.3f, 0.8f, 1.4f, 3f, 8f, 20f];
        var start = sim.Now;
        var next = 0;
        while (next < moments.Length)
        {
            var t = (float)(sim.Now - start);
            if (t < 2.5f)
                him.Tip += (way * 0.06f + Vector3.UnitZ * 0.02f) * Frame;
            if (t >= moments[next])
            {
                Draw(Path.Combine(folder, $"cum-sim-pulled-out-{moments[next].ToString("00.0", CultureInfo.InvariantCulture)}s.png"), world, her, sim, meshes, Crotch);
                next++;
            }

            world.Frame();
            sim.Step(Frame, new Vector3(0f, 1.4f, 2.5f));
        }

        Console.WriteLine($"  inside: {sim.Counts.Leaks} leaks, pull-out snapped at {sim.Counts.LastSnap * 100f:F1} cm, {sim.Counts.Gushes} gushed, {sim.Counts.Drips} drips, {sim.Counts.Pools} pools");
    }

    /// <summary> Filled inside, then the tip leaves at 1.2 m/s: the rope tears off it, and what is left hangs from her opening a moment. </summary>
    private static void FastPull(string folder, CumModelWriter.Mesh[] meshes)
    {
        var (world, her, him, sim) = Scene();
        using var _ = world;
        her.Depth = 0.05f;
        him.Tip = her.ToWorld(her.Opening);
        for (var k = 0; k < 4; k++)
            sim.Fill(Her, 0, 1f, Him, 6100 + k);
        Run(world, sim, 20);
        her.Depth = 0f;
        var way = her.DirectionToWorld(her.OpeningOut);
        float[] moments = [0.1f, 0.25f, 0.45f, 0.7f, 1f];
        var (start, next) = (sim.Now, 0);
        while (next < moments.Length)
        {
            var t = (float)(sim.Now - start);
            if (t < 0.5f)
                him.Tip += way * (1.2f * Frame);
            if (t >= moments[next])
            {
                Draw(Path.Combine(folder, $"cum-sim-fast-pull-{moments[next].ToString("0.00", CultureInfo.InvariantCulture)}s.png"), world, her, sim, meshes, Crotch);
                next++;
            }

            Run(world, sim, 1);
        }

        Run(world, sim, 30);
        Console.WriteLine($"  fast pull: snapped at {sim.Counts.LastSnap * 100f:F1} cm after {sim.Counts.LastSnapAfter:F2} s, shown {sim.Counts.LastPullFor:F2} s in all");
    }

    /// <summary> Six pulses in her mouth, held in 8 s (leaks), pulled out slowly; or pulled out and spat a second later. </summary>
    private static void Mouth(string folder, CumModelWriter.Mesh[] meshes, bool spit)
    {
        var (world, her, him, sim) = Scene();
        using var _ = world;
        her.HasMouth = true;
        her.MouthDepth = 0.04f;
        him.Tip = her.ToWorld(her.LipModel + new Vector3(0f, 0.008f, 0.012f));
        him.TipWay = -her.DirectionToWorld(Vector3.UnitZ);
        Vector3[] marks = [her.ToWorld(her.LipModel), her.ToWorld(her.CornerModel(0)), her.ToWorld(her.CornerModel(1))];
        var face = FaceView(her);
        var name = spit ? "cum-sim-mouth-spit" : "cum-sim-mouth";
        for (var k = 0; k < Deform.Climax.Pulses; k++)
        {
            sim.Fill(Her, 2, Deform.Climax.PulseStrengths[k], Him, 7300 + k);
            Run(world, sim, 36);
        }

        Run(world, sim, spit ? 60 : 60 * 8);
        if (!spit)
            Draw(Path.Combine(folder, $"{name}-held-in.png"), world, her, sim, meshes, face, marks);

        her.MouthDepth = 0f;
        var way = her.DirectionToWorld(Vector3.UnitZ);
        float[] moments = spit ? [1.15f, 1.35f, 1.7f, 3f] : [0.3f, 0.8f, 1.3f, 2.5f, 5f, 16f];
        var (start, next, spat) = (sim.Now, 0, false);
        while (next < moments.Length)
        {
            var t = (float)(sim.Now - start);
            if (t < 1.5f)
                him.Tip += (way * 0.1f - Vector3.UnitY * 0.02f) * Frame;
            if (spit && !spat && t >= 1f)
                spat = sim.PushOut(Her);
            if (t >= moments[next])
            {
                Draw(Path.Combine(folder, $"{name}-{moments[next].ToString("00.00", CultureInfo.InvariantCulture)}s.png"), world, her, sim, meshes, face, marks);
                next++;
            }

            Run(world, sim, 1);
        }

        Console.WriteLine($"  mouth{(spit ? " spat" : string.Empty)}: {sim.Counts.Leaks} leaks, {sim.Counts.Drips} drips, pull-out snapped at {sim.Counts.LastSnap * 100f:F1} cm after {sim.Counts.LastSnapAfter:F2} s, {sim.Counts.Gushes} spilled, {sim.Counts.Swallows} swallowed, {sim.Counts.Spits} spat, {sim.FillOf(Her, 2) * 100f:F0}% left");
    }

    private static void Run(CumTestWorld world, CumSim sim, int frames)
    {
        for (var f = 0; f < frames; f++)
        {
            world.Frame();
            sim.Step(Frame, new Vector3(0f, 1.4f, 2.5f));
        }
    }

    /// <summary> Close on her face from in front, a little to her left and below, chin and all. </summary>
    private static View FaceView(CumTestBody her) => Turned(640, 800, her.ToWorld(her.LipModel) + new Vector3(0f, -0.035f, 0f), new Vector3(-0.3f, 0.12f, -1f), 3200f);

    // ---- drawing ------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary> One picture: <paramref name="Below"/> leaves out what is higher (the body over the floor seen from above). </summary>
    private readonly record struct View(int Width, int Height, Vector3 Middle, Vector3 Forward, Vector3 Up, float PerMetre, float Below = float.PositiveInfinity, bool NoArms = false);

    private static readonly View Front = new(450, 800, new Vector3(0f, 0.85f, 0f), -Vector3.UnitZ, Vector3.UnitY, 440f);
    private static readonly View Side = new(450, 800, new Vector3(0f, 0.85f, 0.05f), -Vector3.UnitX, Vector3.UnitY, 440f);
    private static readonly View Floor = new(450, 800, new Vector3(0f, 0f, 0.2f), -Vector3.UnitY, -Vector3.UnitZ, 900f, 0.3f);

    /// <summary> Close: her chest and belly from in front, a little to her left and above, so what lies on her stands out; her crotch from in front and to her left, a little below, opening and all. </summary>
    private static readonly View Chest = Turned(640, 800, new Vector3(0f, 1.0f, 0.05f), new Vector3(-0.45f, -0.25f, -1f), 1500f);
    private static readonly View Crotch = Turned(640, 800, new Vector3(0f, 0.76f, 0.16f), new Vector3(-0.75f, 0.3f, -0.75f), 2200f, noArms: true);

    /// <summary> A view looking along <paramref name="forward"/>, its up as near the world's up as can be. </summary>
    private static View Turned(int width, int height, Vector3 middle, Vector3 forward, float perMetre, bool noArms = false)
    {
        forward = Vector3.Normalize(forward);
        var up = Vector3.Normalize(Vector3.UnitY - forward * forward.Y);
        return new View(width, height, middle, forward, up, perMetre, NoArms: noArms);
    }

    private static void Draw(string path, CumTestWorld world, CumTestBody her, CumSim sim, CumModelWriter.Mesh[] meshes, View close, Vector3[]? marks = null)
    {
        world.PoseSkin(0);
        View[] views = [Front, Side, close, Floor];
        var width = 0;
        foreach (var view in views)
            width += view.Width;
        var height = views[0].Height;
        var picture = new byte[width * height * 4];
        var left = 0;
        var him = world.All[1];
        foreach (var view in views)
        {
            var canvas = new Canvas(view, world.Floor);
            canvas.Body(her);
            canvas.Dot(him.Tip, 0.006f, new Vector3(0.45f, 0.3f, 0.35f));
            foreach (var mark in marks ?? [])
                canvas.Dot(mark, 0.002f, new Vector3(0.6f, 0.2f, 0.25f));
            for (var l = 0; l < CumSlots.Looks; l++)
            {
                var colour = sim.LookAt(l).Colour;
                for (var s = 0; s < sim.Wanted(l); s++)
                    canvas.Pieces(sim.Pose(l, s), meshes, colour);
            }

            canvas.CopyInto(picture, width, left);
            left += view.Width;
        }

        Png.Save(path, width, height, picture);
        Console.WriteLine($"  {Path.GetFileName(path)}: {sim.Live} pieces");
    }

    private sealed class Canvas
    {
        private readonly View view;
        private readonly Vector3 right, light;
        private readonly Vector3[] colour;
        private readonly float[] depth;

        public Canvas(View view, float floor)
        {
            this.view = view;
            right = Vector3.Normalize(Vector3.Cross(view.Forward, view.Up));
            light = Vector3.Normalize(-view.Forward * 0.7f + view.Up * 0.6f - right * 0.3f);
            colour = new Vector3[view.Width * view.Height];
            depth = new float[view.Width * view.Height];
            Array.Fill(depth, float.NegativeInfinity);
            for (var y = 0; y < view.Height; y++)
            {
                for (var x = 0; x < view.Width; x++)
                {
                    var at = Unproject(x, y);
                    colour[y * view.Width + x] = view.Forward.Y < -0.9f
                        ? FloorColour * (Grid(at.X) || Grid(at.Z) ? 0.8f : 1f)
                        : at.Y < floor ? FloorColour * 0.8f : Back;
                }
            }
        }

        private static bool Grid(float v) => MathF.Abs(v * 10f - MathF.Round(v * 10f)) < 0.02f;

        private Vector3 Unproject(int x, int y)
            => view.Middle + right * ((x - view.Width * 0.5f) / view.PerMetre) + view.Up * ((view.Height * 0.5f - y) / view.PerMetre);

        private Vector3 Project(Vector3 at)
        {
            var d = at - view.Middle;
            return new Vector3(view.Width * 0.5f + Vector3.Dot(d, right) * view.PerMetre, view.Height * 0.5f - Vector3.Dot(d, view.Up) * view.PerMetre, -Vector3.Dot(d, view.Forward));
        }

        /// <summary> The body's skin, each point a little shaded disc. </summary>
        public void Body(CumTestBody body)
        {
            var skin = body.Skin!;
            var radius = MathF.Max(1.2f, skin.Gap * 0.8f * view.PerMetre);
            for (var v = 0; v < skin.Count; v++)
            {
                var n = skin.NowNormal[v];
                if (Vector3.Dot(n, view.Forward) > 0.2f || skin.Now[v].Y > view.Below
                    || (view.NoArms && skin.Bones[skin.BoneOf[v * Entwine.Deform.WholeSkin.Influences]].StartsWith("j_ude", StringComparison.Ordinal)))
                    continue;

                var p = Project(skin.Now[v]);
                var shade = Skin * (0.35f + 0.65f * MathF.Max(0f, Vector3.Dot(n, light)));

                // How much nearer the skin's plane comes a pixel across and down, so a disc seen at a slant does not stand out over what lies on the skin.
                var facing = MathF.Min(Vector3.Dot(n, view.Forward), -0.2f);
                var (perX, perY) = (Vector3.Dot(n, right) / facing / view.PerMetre, -Vector3.Dot(n, view.Up) / facing / view.PerMetre);
                var most = skin.Gap * 1.5f;
                var (x0, x1) = ((int)MathF.Floor(p.X - radius), (int)MathF.Ceiling(p.X + radius));
                var (y0, y1) = ((int)MathF.Floor(p.Y - radius), (int)MathF.Ceiling(p.Y + radius));
                for (var y = Math.Max(0, y0); y <= Math.Min(view.Height - 1, y1); y++)
                {
                    for (var x = Math.Max(0, x0); x <= Math.Min(view.Width - 1, x1); x++)
                    {
                        var (dx, dy) = (x - p.X, y - p.Y);
                        if (dx * dx + dy * dy > radius * radius)
                            continue;

                        // A disc tilted with the skin sits a little nearer or further across it.
                        var z = p.Z - 0.0005f + Math.Clamp(dx * perX + dy * perY, -most, most);
                        Put(x, y, z, shade);
                    }
                }
            }
        }

        /// <summary> A marker: a flat disc, nearest the camera there. </summary>
        public void Dot(Vector3 at, float radius, Vector3 shade)
        {
            var p = Project(at);
            var r = radius * view.PerMetre;
            for (var y = Math.Max(0, (int)(p.Y - r)); y <= Math.Min(view.Height - 1, (int)(p.Y + r)); y++)
            {
                for (var x = Math.Max(0, (int)(p.X - r)); x <= Math.Min(view.Width - 1, (int)(p.X + r)); x++)
                {
                    if ((x - p.X) * (x - p.X) + (y - p.Y) * (y - p.Y) <= r * r)
                        Put(x, y, p.Z + radius, shade);
                }
            }
        }

        /// <summary> A stand-in's pieces: every triangle of the model with its bone placed as posed, lit with a wet highlight. </summary>
        public void Pieces(CumStandInPose pose, CumModelWriter.Mesh[] meshes, Vector3 tint)
        {
            foreach (var mesh in meshes)
            {
                var placed = new Vector3[mesh.Vertices.Length];
                var normals = new Vector3[mesh.Vertices.Length];
                var shown = new bool[mesh.Vertices.Length];
                for (var k = 0; k < mesh.Vertices.Length; k++)
                {
                    var vertex = mesh.Vertices[k];
                    var piece = pose.Bones[vertex.Bone];
                    if (piece.Size.X <= 0f || piece.Size.Y <= 0f || piece.Size.Z <= 0f || piece.At.Y > view.Below)
                        continue;

                    placed[k] = Project(CumModelWriter.BoneOffset(vertex.Bone, piece.At, piece.Turn, piece.Size) + Vector3.Transform(vertex.At * piece.Size, piece.Turn));
                    normals[k] = Vector3.Normalize(Vector3.Transform(vertex.Normal / piece.Size, piece.Turn));
                    shown[k] = true;
                }

                for (var k = 0; k + 2 < mesh.Indices.Length; k += 3)
                {
                    int a = mesh.Indices[k], b = mesh.Indices[k + 1], c = mesh.Indices[k + 2];
                    if (shown[a] && shown[b] && shown[c])
                        Triangle(placed[a], placed[b], placed[c], normals[a], normals[b], normals[c], tint);
                }
            }
        }

        private void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Vector3 tint)
        {
            var area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            if (MathF.Abs(area) < 1e-6f)
                return;

            var x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X))));
            var x1 = Math.Min(view.Width - 1, (int)MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X, c.X))));
            var y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y))));
            var y1 = Math.Min(view.Height - 1, (int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))));
            var half = Vector3.Normalize(light - view.Forward);
            for (var y = y0; y <= y1; y++)
            {
                for (var x = x0; x <= x1; x++)
                {
                    var (px, py) = (x + 0.5f, y + 0.5f);
                    var wa = ((b.X - px) * (c.Y - py) - (b.Y - py) * (c.X - px)) / area;
                    var wb = ((c.X - px) * (a.Y - py) - (c.Y - py) * (a.X - px)) / area;
                    var wc = 1f - wa - wb;
                    if (wa < 0f || wb < 0f || wc < 0f)
                        continue;

                    var n = Vector3.Normalize(na * wa + nb * wb + nc * wc);
                    if (Vector3.Dot(n, view.Forward) > 0f)
                        n = -n;
                    var diffuse = 0.3f + 0.6f * MathF.Max(0f, Vector3.Dot(n, light));
                    var gloss = MathF.Pow(MathF.Max(0f, Vector3.Dot(n, half)), 60f) * 0.9f;
                    Put(x, y, a.Z * wa + b.Z * wb + c.Z * wc, tint * diffuse + new Vector3(gloss));
                }
            }
        }

        private void Put(int x, int y, float z, Vector3 shade)
        {
            var at = y * view.Width + x;
            if (z <= depth[at])
                return;

            depth[at] = z;
            colour[at] = shade;
        }

        public void CopyInto(byte[] picture, int width, int left)
        {
            for (var y = 0; y < view.Height; y++)
            {
                for (var x = 0; x < view.Width; x++)
                {
                    var c = Vector3.Clamp(colour[y * view.Width + x], Vector3.Zero, Vector3.One);
                    var at = (y * width + left + x) * 4;
                    picture[at] = (byte)(c.X * 255f);
                    picture[at + 1] = (byte)(c.Y * 255f);
                    picture[at + 2] = (byte)(c.Z * 255f);
                    picture[at + 3] = 255;
                }
            }
        }
    }
}
