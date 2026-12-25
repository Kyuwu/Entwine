using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text.Json;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Companions;

/// <summary> A model of the user's own for the floating friend: an .obj file on this computer, with the .json beside it if there is one, which says how it goes into an opening
/// and what it looks like. It is read from there and written as Entwine's own model file, as every other model is; nothing of it goes into Entwine's files or to anybody. </summary>
internal static class OwnModels
{
    /// <summary> What the settings call a model of the user's own. </summary>
    public const string Id = "own";

    /// <summary> The most one model file can hold, and the most that is read. </summary>
    public const int MostVertices = 65000, MostTriangles = 120000;

    private const long MostBytes = 96L << 20, MostTextureBytes = 64L << 20, MostMaterialBytes = 1L << 20;

    /// <summary> How big it may be, as its largest side, in metres: smaller or bigger is a file in other units. </summary>
    public const float Least = 0.01f, Most = 3f;

    /// <summary> Its colour where it brings no look of its own. </summary>
    private static readonly CumMaterial.Paint Plain = new(new Vector3(0.93f, 0.6f, 0.66f), 0f, 0.3f, 0f, 0.8f);

    /// <summary> Reads the model at this path; null, and why in words, for one that cannot be used. </summary>
    public static OrbiterModel? Load(string path, out string problem)
    {
        problem = string.Empty;
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                problem = "Its file is not there any more.";
                return null;
            }

            if (!string.Equals(file.Extension, ".obj", StringComparison.OrdinalIgnoreCase) || file.Length > MostBytes)
            {
                problem = file.Length > MostBytes ? "Its file is too big." : "That is no .obj file.";
                return null;
            }

            var side = Path.ChangeExtension(file.FullName, ".json");
            var json = File.Exists(side) && new FileInfo(side).Length < (1 << 20) ? File.ReadAllText(side) : null;
            var key = $"{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}|{json}";
            return Read(File.ReadAllText(file.FullName), json, file.DirectoryName ?? string.Empty, Path.GetFileNameWithoutExtension(file.Name), Hash(key), out problem);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            problem = $"Its file could not be read: {e.Message}";
            return null;
        }
    }

    /// <summary> Changes when the model at this path or the .json beside it does, or when either comes or goes: then it is to be read again. </summary>
    public static (long Length, long Ticks, long SideLength, long SideTicks) Stamp(string path)
    {
        try
        {
            var (file, side) = (new FileInfo(path), new FileInfo(Path.ChangeExtension(path, ".json")));
            var (there, beside) = (file.Exists, side.Exists);
            return (there ? file.Length : -1L, there ? file.LastWriteTimeUtc.Ticks : 0L, beside ? side.Length : -1L, beside ? side.LastWriteTimeUtc.Ticks : 0L);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return (-1L, 0L, -1L, 0L);
        }
    }

    /// <summary> What the Model list calls the model at this path: the name the .json beside it gives, else its file's. Only that is read, not the model. </summary>
    public static string NameOf(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        try
        {
            var side = Path.ChangeExtension(path, ".json");
            if (File.Exists(side) && new FileInfo(side).Length < (1 << 20))
            {
                using var document = JsonDocument.Parse(File.ReadAllText(side), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("name", out var said) && said.ValueKind == JsonValueKind.String
                    && said.GetString()?.Trim() is { Length: > 0 } called)
                    name = called;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or JsonException)
        {
            // Its file's name does then.
        }

        // Shown as a label: "##" would cut it short.
        name = name.Replace("##", "#", StringComparison.Ordinal);
        return name.Length > 40 ? name[..40] : name.Length > 0 ? name : "Your own";
    }

    /// <summary> A model from the text of an .obj file and of its .json (null for none), whose look files lie in "folder". </summary>
    internal static OrbiterModel? Read(string obj, string? json, string folder, string name, uint key, out string problem)
    {
        if (!ReadObj(obj, out var points, out var uvs, out var normals, out var corners, out var materials, out var faceMaterial, out problem))
            return null;

        Info info;
        try
        {
            info = json != null ? ReadInfo(json, folder) : default;
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException or KeyNotFoundException or ArgumentException)
        {
            problem = $"Its .json could not be read: {e.Message}";
            return null;
        }

        if (info.Problem is { Length: > 0 } why)
        {
            problem = why;
            return null;
        }

        // Its paints: one for each material its .json gives a paint, in the order they come; the plain one for the rest. With a look of its own they are not used.
        var paints = new List<CumMaterial.Paint>();
        var paintOf = new int[materials.Count];
        var plainAt = -1;
        for (var m = 0; m < materials.Count; m++)
        {
            if (info.Paints != null && info.Paints.TryGetValue(materials[m], out var given) && paints.Count < OrbiterShapes.MostPaints - 1)
            {
                paintOf[m] = paints.Count;
                paints.Add(given);
            }
            else
            {
                paintOf[m] = plainAt = plainAt >= 0 ? plainAt : paints.Count;
                if (plainAt == paints.Count)
                    paints.Add(Plain);
            }
        }

        if (paints.Count == 0)
            paints.Add(Plain);
        int PaintAt(int corner) => info.Look != null || faceMaterial.Count <= corner / 3 || faceMaterial[corner / 3] < 0 ? 0 : paintOf[faceMaterial[corner / 3]];

        // One vertex for each point, texture point, normal and paint that go together.
        var made = new Dictionary<(int, int, int, int), int>();
        var at = new List<Vector3>();
        var uv = new List<Vector2>();
        var normal = new List<Vector3>();
        var paintAt = new List<int>();
        var indices = new List<ushort>();
        var smooth = normals.Count == 0 ? SmoothNormals(points, corners) : null;
        for (var corner = 0; corner < corners.Count; corner++)
        {
            var (p, t, n) = corners[corner];
            var paint = PaintAt(corner);
            if (!made.TryGetValue((p, t, n, paint), out var index))
            {
                if (at.Count >= MostVertices)
                {
                    problem = $"It has more than {MostVertices} points; one model file holds no more.";
                    return null;
                }

                made[(p, t, n, paint)] = index = at.Count;
                at.Add(points[p]);
                paintAt.Add(paint);

                // .obj counts the texture's height from below, the game from above.
                uv.Add(t >= 0 ? new Vector2(uvs[t].X, 1f - uvs[t].Y) : new Vector2(0.5f));
                normal.Add(n >= 0 ? normals[n] : smooth![p]);
            }

            indices.Add((ushort)index);
        }

        var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var p in at)
            (low, high) = (Vector3.Min(low, p), Vector3.Max(high, p));
        var largest = MathF.Max(high.X - low.X, MathF.Max(high.Y - low.Y, high.Z - low.Z));
        if (!(largest >= Least && largest <= Most))
        {
            problem = $"It is {largest:0.###} across; give it in metres, between {Least} and {Most}.";
            return null;
        }

        if (info.Fit is { } told && !Fits(told, low, high))
        {
            problem = "Its .json does not fit this model. Give its numbers in metres, as in the .obj.";
            return null;
        }

        // Its middle goes to the origin, as every model's is: it turns and floats about that.
        var middle = (low + high) / 2f;
        var fit = info.Fit ?? Measure(at, low, high);
        fit = fit with { Tip = fit.Tip - middle };
        var look = info.Look;
        var (tangents, hands) = Tangents(at, normal, uv, indices);

        // Its shaft in slices from where it stops going in to its tip, one bone each: its chain of bones in an opening, and how one that cums pumps. Balls its .json says it has
        // swing on a bone of their own: what lies by the root of its shaft, toward its underside (+z) and well off the shaft. The rest is on bone 0.
        var stop = fit.Tip - fit.Way * fit.Length;
        var line = new Vector3(fit.Tip.X, 0f, fit.Tip.Z);
        var ballsBone = info.Balls ? 1 + OrbiterModel.Slices : -1;
        bool InBalls(Vector3 p)
        {
            var along = Vector3.Dot(p - stop, fit.Way);
            var across = p - stop - fit.Way * along;
            return ballsBone > 0 && along < BallsAlong * fit.Length && across.Length() > BallsOff * fit.Radius && Vector3.Dot(across, Vector3.UnitZ) > 0.5f * fit.Radius;
        }

        var (ballsSum, ballsCount) = (Vector3.Zero, 0);
        int BoneOf(Vector3 p)
        {
            if (!InBalls(p))
                return OrbiterModel.SliceOf(p, fit);
            (ballsSum, ballsCount) = (ballsSum + p, ballsCount + 1);
            return ballsBone;
        }

        var vertices = new CumModelWriter.Vertex[at.Count];
        for (var i = 0; i < vertices.Length; i++)
        {
            var n = normal[i].LengthSquared() > 1e-12f ? Vector3.Normalize(normal[i]) : Vector3.UnitY;

            // As the game's own models keep it: the bitangent against normal and tangent, and the hand of the texture.
            vertices[i] = new CumModelWriter.Vertex
            {
                At = at[i] - middle, Normal = n, Bitangent = tangents[i], Hand = hands[i], Uv = look != null ? uv[i] : OrbiterShapes.Patch(paintAt[i]), Bone = BoneOf(at[i] - middle),
            };
        }

        // Its shaft as it really lies: a .json, or its box, may put the line beside the shaft, a shaft may be a little bent, and a radius measured from a line beside it is
        // too thick. Its chain goes through the shaft itself, joint by joint, and its slices and balls are found again by that; measured twice, as the first cut was rough.
        Vector3[]? joints = null;
        for (var pass = 0; pass < 2; pass++)
        {
            var (shaft, through) = ShaftOf(vertices, fit, ballsBone, info.Fit != null ? info.Fit.Value.Radius : null);
            if (shaft is not { } measured)
                break;

            // Stood up straight on its shaft, as every model stands and as it is laid along a way in: +y from its root to its tip.
            if (Vector3.Dot(measured.Way, Vector3.UnitY) < 0.999999f)
            {
                var upright = DeformMath.FromTo(measured.Way, Vector3.UnitY);
                for (var i = 0; i < vertices.Length; i++)
                {
                    ref var v = ref vertices[i];
                    (v.At, v.Normal, v.Bitangent) = (Vector3.Transform(v.At, upright), Vector3.Transform(v.Normal, upright), Vector3.Transform(v.Bitangent, upright));
                }

                for (var k = 0; k < through!.Length; k++)
                    through[k] = Vector3.Transform(through[k], upright);
                measured = measured with { Tip = Vector3.Transform(measured.Tip, upright), Way = Vector3.UnitY };
            }

            (fit, joints) = (measured, through);
            (stop, line, ballsSum, ballsCount) = (fit.Tip - fit.Way * fit.Length, new Vector3(fit.Tip.X, 0f, fit.Tip.Z), Vector3.Zero, 0);
            for (var i = 0; i < vertices.Length; i++)
                vertices[i].Bone = BoneOf(vertices[i].At);
        }

        var balls = ballsCount >= BallsLeast;
        if (!balls && ballsBone > 0)
        {
            for (var i = 0; i < vertices.Length; i++)
            {
                if (vertices[i].Bone == ballsBone)
                    vertices[i].Bone = OrbiterModel.SliceOf(vertices[i].At, fit);
            }
        }

        // Held in a hand by its base, its tip out past the thumb.
        var gripAt = fit.Tip - fit.Way * MathF.Max(fit.Length - MathF.Min(0.045f, 0.3f * fit.Length), 0f);

        return new OrbiterModel
        {
            Id = $"{Id}-{key:x8}", Name = info.Name is { Length: > 0 } called ? called : name, Paints = [.. paints], Parts = 1 + OrbiterModel.Slices + (balls ? 1 : 0), Cums = info.Cums,
            Line = line, Joints = joints, Balls = balls ? ballsBone : -1, BallsFrom = stop + fit.Way * (0.05f * fit.Length) + Vector3.UnitZ * (0.8f * fit.Radius),
            BallsMiddle = balls ? ballsSum / ballsCount : Vector3.Zero,
            Grip = new OrbiterGrip(gripAt, Math.Clamp(fit.Radius, 0.009f, 0.04f), 1f), Shape = _ => { },
            Made = new CumModelWriter.Mesh { Vertices = vertices, Indices = [.. indices], FirstBone = 0 }, Fit = fit, Look = look,
        };
    }

    /// <summary> A slice of the shaft is measured with at least this many points in it; the curve is fitted through at least this many slices, and bent only with this many.
    /// A slice is shaft as wide as this share of the usual, and no wider: a narrowing head, a flaring base or balls are left out. A .json's own radius is kept while it is
    /// within this share of what is measured. The shaft bends from a straight line by at most this share of its radius. </summary>
    private const int SliceLeast = 8, SlicesLeast = 4, SlicesBent = 6;
    private const float SliceNarrowest = 0.8f, SliceWidest = 1.3f, RadiusNear = 0.15f, BowMost = 0.5f;

    /// <summary> Where its shaft really lies, from the points of each slice it is cut into now (their bones, the balls' left out): the middle of each across the way, a gentle
    /// curve fitted through those middles, the joints of its chain on that curve with its tip past the last (Slices + 1 points), and its line from its first joint to its tip
    /// with how thick it is round (the .json's own where that is near). Null for one with too little of a shaft to measure. </summary>
    internal static (OrbiterFit? Fit, Vector3[]? Joints) ShaftOf(CumModelWriter.Vertex[] vertices, OrbiterFit fit, int ballsBone, float? givenRadius)
    {
        const int n = OrbiterModel.Slices;
        var stop = fit.Tip - fit.Way * fit.Length;
        var across = Vector3.Normalize(Vector3.Cross(fit.Way, MathF.Abs(fit.Way.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        var other = Vector3.Cross(fit.Way, across);
        Span<float> lowA = stackalloc float[n], highA = stackalloc float[n], lowB = stackalloc float[n], highB = stackalloc float[n];
        Span<int> counts = stackalloc int[n];
        lowA.Fill(float.MaxValue);
        lowB.Fill(float.MaxValue);
        highA.Fill(float.MinValue);
        highB.Fill(float.MinValue);
        foreach (var v in vertices)
        {
            var k = v.Bone - 1;
            if (k < 0 || k >= n || v.Bone == ballsBone)
                continue;

            var off = v.At - stop;
            var (a, b) = (Vector3.Dot(off, across), Vector3.Dot(off, other));
            (lowA[k], highA[k], lowB[k], highB[k], counts[k]) = (MathF.Min(lowA[k], a), MathF.Max(highA[k], a), MathF.Min(lowB[k], b), MathF.Max(highB[k], b), counts[k] + 1);
        }

        // Each slice's middle and how far it reaches round; the usual reach of them all.
        Span<float> half = stackalloc float[n], reach = stackalloc float[n];
        var counted = 0;
        for (var k = 0; k < n; k++)
        {
            half[k] = counts[k] >= SliceLeast ? 0.25f * (highA[k] - lowA[k] + highB[k] - lowB[k]) : 0f;
            if (half[k] > 0f)
                reach[counted++] = half[k];
        }

        if (counted < SlicesLeast)
            return (null, null);
        reach[..counted].Sort();
        var usual = reach[counted / 2];

        // Through the middles of the slices that are shaft, by least squares: across and other against how far along, as a share of its length.
        var (powers, sumsA, sumsB) = (new double[3, 3], new double[3], new double[3]);
        var (used, inner) = (0, 0);
        Span<float> radii = stackalloc float[n];
        for (var k = 0; k < n; k++)
        {
            if (!(half[k] >= SliceNarrowest * usual && half[k] <= SliceWidest * usual))
                continue;

            var u = (k + 0.5) / n;
            var (a, b) = ((lowA[k] + highA[k]) * 0.5, (lowB[k] + highB[k]) * 0.5);
            for (var i = 0; i < 3; i++)
            {
                for (var j = 0; j < 3; j++)
                    powers[i, j] += Math.Pow(u, i + j);
                sumsA[i] += a * Math.Pow(u, i);
                sumsB[i] += b * Math.Pow(u, i);
            }

            used++;
            if (k > 0 && k + 1 < n)
                radii[inner++] = half[k];
        }

        if (used < SlicesLeast)
            return (null, null);

        // Its thickness round: the usual of the slices between root and head.
        radii[..inner].Sort();
        var measured = inner > 0 ? radii[inner / 2] : usual;
        var radius = givenRadius is { } said && MathF.Abs(said - measured) <= RadiusNear * measured ? said : measured;

        // Bent a little at most, and only with enough slices to say so: a straight line otherwise.
        var bends = used >= SlicesBent;
        var (curveA, curveB) = (Solve(powers, sumsA, bends), Solve(powers, sumsB, bends));

        // Its bend, c2 of c0 + c1 u + c2 u², is four times as much as its middle bows off the straight line between its ends.
        var (bend, bendMost) = (Math.Sqrt(curveA[2] * curveA[2] + curveB[2] * curveB[2]), 4.0 * BowMost * radius);
        if (bend > bendMost)
        {
            var keep = bendMost / bend;
            (curveA, curveB) = (FitWith(powers, sumsA, curveA[2] * keep), FitWith(powers, sumsB, curveB[2] * keep));
        }

        var joints = new Vector3[n + 1];
        for (var k = 0; k <= n; k++)
        {
            var u = (double)k / n;
            var (a, b) = (curveA[0] + curveA[1] * u + curveA[2] * u * u, curveB[0] + curveB[1] * u + curveB[2] * u * u);
            joints[k] = stop + fit.Way * (fit.Length * (float)u) + across * (float)a + other * (float)b;
        }

        var line = joints[n] - joints[0];
        return line.Length() > 1e-4f ? (new OrbiterFit(joints[n], Vector3.Normalize(line), line.Length(), radius), joints) : (null, null);
    }

    /// <summary> The curve c0 + c1 u + c2 u² by least squares from its sums (u's powers in "m", the values' in "v"): bent, or with c2 = 0 a line where it is not to bend
    /// or that cannot be told. </summary>
    private static double[] Solve(double[,] m, double[] v, bool bends)
    {
        if (!bends)
            return FitWith(m, v, 0.0);

        var (a, b, c) = (m[0, 0], m[0, 1], m[0, 2]);
        var (d, e, f) = (m[1, 1], m[1, 2], m[2, 2]);
        var det = a * (d * f - e * e) - b * (b * f - e * c) + c * (b * e - d * c);
        if (Math.Abs(det) < 1e-12)
            return FitWith(m, v, 0.0);

        double Det(double x, double y, double z, double p, double q, double r, double s, double t, double w) => x * (q * w - r * t) - y * (p * w - r * s) + z * (p * t - q * s);
        return [Det(v[0], b, c, v[1], d, e, v[2], e, f) / det, Det(a, v[0], c, b, v[1], e, c, v[2], f) / det, Det(a, b, v[0], b, d, v[1], c, e, v[2]) / det];
    }

    /// <summary> The best line c0 + c1 u under a bend c2 u² that is given, from the sums. </summary>
    private static double[] FitWith(double[,] m, double[] v, double bend)
    {
        var (y0, y1) = (v[0] - bend * m[0, 2], v[1] - bend * m[1, 2]);
        var det = m[0, 0] * m[1, 1] - m[0, 1] * m[0, 1];
        return Math.Abs(det) < 1e-12 ? [y0 / Math.Max(m[0, 0], 1.0), 0.0, bend] : [(y0 * m[1, 1] - y1 * m[0, 1]) / det, (y1 * m[0, 0] - y0 * m[0, 1]) / det, bend];
    }

    /// <summary> Balls lie by the root of the shaft: no further along it than this share of how far it goes in, further off its line than this many of its radius; and they are at least so many points. </summary>
    private const float BallsAlong = 0.25f, BallsOff = 1.15f;
    private const int BallsLeast = 24;

    /// <summary> How far outside the model's box the tip and stop of its .json may lie, in metres: in centimetres or millimetres they lie metres off, and a hand would hold it by nothing. </summary>
    private const float FitBeside = 0.03f;

    /// <summary> What a .json says of how a model goes in can be true of a model this big: from its tip to as deep as it goes it lies in the model, and it is no thicker. False for numbers that are none. </summary>
    private static bool Fits(in OrbiterFit fit, Vector3 low, Vector3 high)
    {
        var (size, room) = (high - low, new Vector3(FitBeside));
        bool In(Vector3 p) => Vector3.Max(p, low - room) == p && Vector3.Min(p, high + room) == p;
        return In(fit.Tip) && In(fit.Tip - fit.Way * fit.Length) && fit.Radius <= 0.5f * MathF.Max(size.X, MathF.Max(size.Y, size.Z)) + FitBeside;
    }

    /// <summary> What the .json beside a model says. </summary>
    private record struct Info(string? Name, OrbiterFit? Fit, OrbiterLook? Look, string? Problem, Dictionary<string, CumMaterial.Paint>? Paints = null, bool Cums = false, bool Balls = false);

    private static Info ReadInfo(string json, string folder)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        var root = document.RootElement;
        var name = root.TryGetProperty("name", out var said) && said.ValueKind == JsonValueKind.String ? said.GetString() : null;
        if (name is { Length: > 40 })
            name = name[..40];

        OrbiterFit? fit = null;
        if (Point(root, "tip") is { } tip && Point(root, "stop") is { } stop && Number(root, "shaft radius") is { } radius && Vector3.Distance(tip, stop) > 0.005f)
        {
            var length = Number(root, "insertable length") ?? Vector3.Distance(tip, stop);
            if (length > 0.005f && radius > 0.001f)
                fit = new OrbiterFit(tip, Vector3.Normalize(tip - stop), length, radius);
        }

        OrbiterLook? look = null;
        if (root.TryGetProperty("look", out var how) && how.ValueKind == JsonValueKind.Object)
        {
            look = Look(how, folder, out var why);
            if (look == null)
                return new Info(name, fit, null, why);
        }

        // Paints by the names of the .obj's materials: a colour, and how much it glows, how rough, how metal and how shiny it is.
        Dictionary<string, CumMaterial.Paint>? paints = null;
        if (root.TryGetProperty("paints", out var given) && given.ValueKind == JsonValueKind.Object)
        {
            paints = new Dictionary<string, CumMaterial.Paint>(StringComparer.Ordinal);
            foreach (var entry in given.EnumerateObject())
            {
                if (entry.Value.ValueKind != JsonValueKind.Object || Point(entry.Value, "colour") is not { } colour)
                    continue;

                float Of(string key, float usual, float most) => Number(entry.Value, key) is { } v ? Math.Clamp(v, 0f, most) : usual;
                paints[entry.Name] = new CumMaterial.Paint(Vector3.Clamp(colour, Vector3.Zero, Vector3.One), Of("glow", 0f, 4f), Of("roughness", 0.35f, 1f), Of("metal", 0f, 1f), Of("specular", 0.8f, 1f));
            }
        }

        var cums = root.TryGetProperty("cums", out var said2) && said2.ValueKind == JsonValueKind.True;
        var balls = root.TryGetProperty("balls", out var said3) && said3.ValueKind == JsonValueKind.True;
        return new Info(name, fit, look, null, paints, cums, balls);
    }

    /// <summary> Its own material and textures: only those the material names, each from a file beside the .json. </summary>
    private static OrbiterLook? Look(JsonElement how, string folder, out string why)
    {
        why = string.Empty;
        if (!how.TryGetProperty("material", out var m) || m.GetString() is not { Length: > 0 } materialName || !how.TryGetProperty("textures", out var given) || given.ValueKind != JsonValueKind.Object)
        {
            why = "Its .json has a look without its material or textures.";
            return null;
        }

        // Before anything asks for it: only asking Windows for a file on another computer can sign the user in there.
        const string elsewhere = "Its .json names a file that is not beside it.";
        if (Beside(folder, materialName) is not { } material)
        {
            why = elsewhere;
            return null;
        }

        if (!File.Exists(material) || new FileInfo(material).Length > MostMaterialBytes)
        {
            why = File.Exists(material) ? "Its material file is too big." : "Its material file is not there.";
            return null;
        }

        if (CumMaterial.Read(File.ReadAllBytes(material), out var unread) is not { } parts)
        {
            why = $"Its material could not be read: {unread}";
            return null;
        }

        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in given.EnumerateObject())
        {
            if (entry.Value.GetString() is not { Length: > 0 } name)
                continue;

            if (Beside(folder, name) is not { } file)
            {
                why = elsewhere;
                return null;
            }

            files[entry.Name.Replace('\\', '/').ToLowerInvariant()] = file;
        }

        var textures = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var named in parts.Textures)
        {
            var gamePath = named.Replace('\\', '/').ToLowerInvariant();
            if (!GamePath(gamePath) || !files.TryGetValue(gamePath, out var file) || !File.Exists(file) || new FileInfo(file).Length > MostTextureBytes)
            {
                why = $"Its look has no file for the texture {named}.";
                return null;
            }

            textures[gamePath] = file;
        }

        return new OrbiterLook(material, textures);
    }

    /// <summary> The full path of a file a .json names: beside it or in a folder below, else null, as for another computer, a drive, a way up or a device. It goes by the name alone; nothing is asked of the disk or the network. </summary>
    internal static string? Beside(string folder, string name)
    {
        if (name.Length == 0 || name[0] is '/' or '\\' || name.Contains(':'))
            return null;

        foreach (var part in name.Split('/', '\\'))
        {
            // Windows leaves out the dots and spaces a name ends with, so there is more than one way to write "..".
            var bare = part.TrimEnd(' ', '.');
            if ((bare.Length == 0 && part != ".") || IsDevice(bare))
                return null;
        }

        var root = Path.GetFullPath(folder);
        if (!Path.EndsInDirectorySeparator(root))
            root += Path.DirectorySeparatorChar;
        var path = Path.GetFullPath(Path.Combine(root, name));
        return path.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? path : null;
    }

    /// <summary> A name Windows takes for a device in any folder, with or without something after a dot. </summary>
    private static bool IsDevice(string part)
    {
        var name = part.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        return name is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" or "CLOCK$"
               || (name.Length == 4 && name[..3] is "COM" or "LPT" && name[3] is (>= '0' and <= '9') or '\u00B9' or '\u00B2' or '\u00B3');
    }

    /// <summary> A texture's path in the game, as a material names it: nothing that leaves the game's own folders. </summary>
    private static bool GamePath(string path)
        => path.Length is > 6 and < 200 && path.EndsWith(".tex", StringComparison.Ordinal) && !path.Contains("..", StringComparison.Ordinal) && !path.StartsWith('/') && !path.Contains(':')
           && (path.StartsWith("chara/", StringComparison.Ordinal) || path.StartsWith("bgcommon/", StringComparison.Ordinal) || path.StartsWith("common/", StringComparison.Ordinal));

    private static Vector3? Point(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 3)
            return null;

        var p = new Vector3(value[0].GetSingle(), value[1].GetSingle(), value[2].GetSingle());
        return float.IsFinite(p.X + p.Y + p.Z) ? p : null;
    }

    private static float? Number(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.GetSingle() is var number && float.IsFinite(number) ? number : null;

    /// <summary> Where no .json says how it goes in: it points up (+y), its tip is its top, and it is as thick as it is round its middle line halfway up. </summary>
    private static OrbiterFit Measure(List<Vector3> at, Vector3 low, Vector3 high)
    {
        var (mid, length) = ((low + high) / 2f, high.Y - low.Y);
        var radii = new List<float>();
        foreach (var p in at)
        {
            if (p.Y > low.Y + 0.3f * length && p.Y < low.Y + 0.7f * length)
                radii.Add(new Vector2(p.X - mid.X, p.Z - mid.Z).Length());
        }

        radii.Sort();
        var radius = radii.Count > 0 ? radii[radii.Count / 2] : 0.25f * (high.X - low.X);
        return new OrbiterFit(new Vector3(mid.X, high.Y, mid.Z), Vector3.UnitY, length, MathF.Max(radius, 0.002f));
    }

    /// <summary> Normals for a file that has none: each point's as the faces round it have it. </summary>
    private static Vector3[] SmoothNormals(List<Vector3> points, List<(int P, int T, int N)> corners)
    {
        var sums = new Vector3[points.Count];
        for (var i = 0; i + 2 < corners.Count; i += 3)
        {
            var (a, b, c) = (corners[i].P, corners[i + 1].P, corners[i + 2].P);
            var face = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
            (sums[a], sums[b], sums[c]) = (sums[a] + face, sums[b] + face, sums[c] + face);
        }

        for (var i = 0; i < sums.Length; i++)
            sums[i] = sums[i].LengthSquared() > 1e-20f ? Vector3.Normalize(sums[i]) : Vector3.UnitY;
        return sums;
    }

    /// <summary> Each vertex's bitangent and hand as the game's own models keep them (the mod this was tried on has them so): the bitangent against the normal and the texture's
    /// sideways direction, and the hand -1 where the texture's other direction goes the usual way round. </summary>
    internal static (Vector3[] Bitangents, float[] Hands) Tangents(List<Vector3> at, List<Vector3> normal, List<Vector2> uv, List<ushort> indices)
    {
        var (sideways, upways) = (new Vector3[at.Count], new Vector3[at.Count]);
        for (var i = 0; i + 2 < indices.Count; i += 3)
        {
            var (a, b, c) = (indices[i], indices[i + 1], indices[i + 2]);
            var (e1, e2) = (at[b] - at[a], at[c] - at[a]);
            var (d1, d2) = (uv[b] - uv[a], uv[c] - uv[a]);
            var r = d1.X * d2.Y - d2.X * d1.Y;
            if (MathF.Abs(r) < 1e-12f)
                continue;

            var (t, s) = ((e1 * d2.Y - e2 * d1.Y) / r, (e2 * d1.X - e1 * d2.X) / r);
            foreach (var v in (ReadOnlySpan<int>)[a, b, c])
                (sideways[v], upways[v]) = (sideways[v] + t, upways[v] + s);
        }

        var (bitangents, hands) = (new Vector3[at.Count], new float[at.Count]);
        for (var i = 0; i < at.Count; i++)
        {
            var n = normal[i].LengthSquared() > 1e-12f ? Vector3.Normalize(normal[i]) : Vector3.UnitY;
            var t = sideways[i] - n * Vector3.Dot(n, sideways[i]);
            if (!(t.LengthSquared() > 1e-12f))
                t = Vector3.Cross(n, MathF.Abs(n.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitZ);
            var across = Vector3.Normalize(Vector3.Cross(n, Vector3.Normalize(t)));
            var hand = Vector3.Dot(across, upways[i]) < 0f ? -1f : 1f;
            (bitangents[i], hands[i]) = (-across, -hand);
        }

        return (bitangents, hands);
    }

    /// <summary> Reads the points, texture points, normals and triangles of an .obj file. Faces of more than three corners are cut into triangles. </summary>
    internal static bool ReadObj(string text, out List<Vector3> points, out List<Vector2> uvs, out List<Vector3> normals, out List<(int P, int T, int N)> corners, out string problem)
        => ReadObj(text, out points, out uvs, out normals, out corners, out _, out _, out problem);

    /// <summary> The same, with the material ("usemtl") of each triangle: its number in "materials", in the order they come; -1 for none said. </summary>
    internal static bool ReadObj(string text, out List<Vector3> points, out List<Vector2> uvs, out List<Vector3> normals, out List<(int P, int T, int N)> corners,
        out List<string> materials, out List<int> faceMaterial, out string problem)
    {
        (points, uvs, normals, corners, materials, faceMaterial, problem) = ([], [], [], [], [], [], string.Empty);
        var material = -1;
        var face = new List<(int, int, int)>(8);
        Span<Range> parts = stackalloc Range[MostCorners + 1];
        foreach (var raw in text.AsSpan().EnumerateLines())
        {
            var line = raw.Trim();
            if (line.Length < 2 || line[0] == '#')
                continue;

            var count = line.SplitAny(parts, " \t", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (count < 2)
                continue;

            var kind = line[parts[0]];
            if (kind.SequenceEqual("usemtl"))
            {
                var named = line[parts[1]].ToString();
                material = materials.IndexOf(named);
                if (material < 0)
                {
                    materials.Add(named);
                    material = materials.Count - 1;
                }
            }
            else if (kind.SequenceEqual("v"))
            {
                var p = new Vector3(Number(line, parts, count, 1), Number(line, parts, count, 2), Number(line, parts, count, 3));
                if (!float.IsFinite(p.X + p.Y + p.Z))
                {
                    problem = "A point in it is no number.";
                    return false;
                }

                points.Add(p);
            }
            else if (kind.SequenceEqual("vt"))
            {
                var t = new Vector2(Number(line, parts, count, 1), count > 2 ? Number(line, parts, count, 2) : 0f);
                uvs.Add(float.IsFinite(t.X + t.Y) ? t : Vector2.Zero);
            }
            else if (kind.SequenceEqual("vn"))
            {
                var n = new Vector3(Number(line, parts, count, 1), Number(line, parts, count, 2), Number(line, parts, count, 3));
                normals.Add(float.IsFinite(n.X + n.Y + n.Z) && n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Vector3.UnitY);
            }
            else if (kind.SequenceEqual("f"))
            {
                if (count > MostCorners)
                {
                    problem = $"A face in it has more than {MostCorners - 1} corners.";
                    return false;
                }

                face.Clear();
                for (var i = 1; i < count; i++)
                {
                    var corner = line[parts[i]];
                    if (!Corner(corner, points.Count, uvs.Count, normals.Count, out var one))
                    {
                        problem = "A face in it names a point it does not have.";
                        return false;
                    }

                    face.Add(one);
                }

                for (var i = 1; i + 1 < face.Count; i++)
                {
                    corners.Add(face[0]);
                    corners.Add(face[i]);
                    corners.Add(face[i + 1]);
                    faceMaterial.Add(material);
                }

                if (corners.Count > 3 * MostTriangles)
                {
                    problem = $"It has more than {MostTriangles} triangles.";
                    return false;
                }
            }
        }

        if (corners.Count == 0)
        {
            problem = "It has no faces.";
            return false;
        }

        // Only normals for all its corners or for none: a mix is read as none.
        foreach (var (_, _, n) in corners)
        {
            if (n < 0)
            {
                normals.Clear();
                for (var i = 0; i < corners.Count; i++)
                    corners[i] = corners[i] with { N = -1 };
                break;
            }
        }

        return true;
    }

    /// <summary> The most corners one face may have, and one more for its "f". </summary>
    private const int MostCorners = 64;

    private static float Number(ReadOnlySpan<char> line, ReadOnlySpan<Range> parts, int count, int i)
        => i < count && float.TryParse(line[parts[i]], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && float.IsFinite(value) ? value : float.NaN;

    /// <summary> One corner of a face: "p", "p/t", "p//n" or "p/t/n", counted from 1, or from the end when below 0. </summary>
    private static bool Corner(ReadOnlySpan<char> corner, int points, int uvs, int normals, out (int P, int T, int N) one)
    {
        one = (-1, -1, -1);
        Span<Range> parts = stackalloc Range[3];
        var count = corner.Split(parts, '/');
        var (p, t, n) = (Index(corner, parts, count, 0, points), Index(corner, parts, count, 1, uvs), Index(corner, parts, count, 2, normals));
        if (p < 0 || t == -2 || n == -2)
            return false;

        one = (p, t, n);
        return true;
    }

    /// <summary> Which of "total" things part i of a corner names: -1 for none said, -2 for one that is not there. </summary>
    private static int Index(ReadOnlySpan<char> corner, ReadOnlySpan<Range> parts, int count, int i, int total)
    {
        if (i >= count || corner[parts[i]].Length == 0 || !int.TryParse(corner[parts[i]], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
            return -1;

        var at = n > 0 ? n - 1 : total + n;
        return at >= 0 && at < total ? at : -2;
    }

    /// <summary> A short number for a file as it is now: a model file of another is named otherwise, and a file the game may have open is never written over. </summary>
    private static uint Hash(string text)
    {
        var hash = 2166136261u;
        foreach (var c in text)
            hash = (hash ^ c) * 16777619u;
        return hash;
    }
}
