using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Entwine.Deform;

namespace Entwine.Portraits;

/// <summary> A corner of a drawn body: at rest, and with the four bones that carry it most. </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct BodyCorner
{
    public Vector3 At, Facing;
    public Vector2 Uv;
    public ushort Bone0, Bone1, Bone2, Bone3;
    public byte Share0, Share1, Share2, Share3;
}

/// <summary> A run of triangles of one material: which slot of the character it is in, and which of that model's materials. </summary>
internal readonly record struct BodyPart(int First, int Count, int Slot, int Material, string Name);

/// <summary> Everything somebody shows, as one set of triangles at rest on their own kind of body. Made once for a look, on a worker. </summary>
internal sealed class BodyShape
{
    public BodyCorner[] Corners { get; init; } = [];
    public int[] Order { get; init; } = [];
    public BodyPart[] Parts { get; init; } = [];

    /// <summary> The bones it hangs on: of its own, each corner names them by their place in here. </summary>
    public string[] Bones { get; init; } = [];

    /// <summary> What does not hang on the body itself goes with the head; the rest of that with the hips. </summary>
    public bool[] OnHead { get; init; } = [];

    /// <summary> Of each bone those above it, the nearest first: for a body that does not have the bone itself. </summary>
    public string[][] Above { get; init; } = [];

    /// <summary> As many bones as the graphics card is given for one body. </summary>
    public const int MostBones = 768;

    /// <summary> Corners nearer than this are one, in metres: half a pixel in a picture. Coarser for a body of more triangles than are wanted. </summary>
    private static readonly float[] Cells = [0.005f, 0.008f, 0.012f, 0.02f];
    private const int MostTriangles = 170_000;

    /// <summary> Corners this far apart on a texture stay two: a seam. </summary>
    private const float UvCell = 1f / 48f;

    /// <summary> As many models are worked on at a time: the game goes on meanwhile. </summary>
    private const int AtOnce = 4;

    /// <summary> Null when nothing of it can be read. "read" opens a file by its place on the disk or in the game, and is asked by several threads at once. </summary>
    public static BodyShape? Make(SurfaceJob job, RaceDeform? table, Func<string, byte[]?> read)
    {
        // The game's stand-in for a whole body is never shown.
        var seen = job.Models.FindAll(one => !NameOf(one).Contains("b0003_top", StringComparison.Ordinal));
        var models = new MdlGeometry?[seen.Count];
        var some = new ParallelOptions { MaxDegreeOfParallelism = AtOnce };
        Parallel.For(0, models.Length, some, i => models[i] = MdlGeometry.Parse(read(seen[i].Path), out _, looks: true));
        foreach (var cell in Cells)
        {
            var pieces = new Piece?[models.Length];
            Parallel.For(0, models.Length, some, i => pieces[i] = models[i] is { } model ? new Piece(job, seen[i], model, table, cell) : null);
            if (pieces.Sum(piece => piece?.Order.Count ?? 0) / 3 <= MostTriangles || cell == Cells[^1])
                return Whole(pieces, job.Bind);
        }

        return null;
    }

    /// <summary> All models as one: each bone once, and the corners of one after those of the other. </summary>
    private static BodyShape? Whole(Piece?[] pieces, BindPose? rest)
    {
        var (corners, order, parts) = (new List<BodyCorner>(1 << 16), new List<int>(1 << 18), new List<BodyPart>());
        var (bones, onHead, places) = (new List<string>(), new List<bool>(), new Dictionary<(string, bool), int>());
        foreach (var piece in pieces)
        {
            if (piece == null || piece.Order.Count == 0)
                continue;

            var at = Array.ConvertAll(piece.Model.Bones, name =>
            {
                if (!places.TryGetValue((name, piece.Head), out var place))
                {
                    places[(name, piece.Head)] = place = bones.Count;
                    bones.Add(name);
                    onHead.Add(piece.Head);
                }

                return (ushort)place;
            });
            var (firstCorner, firstOrder) = (corners.Count, order.Count);
            foreach (var corner in piece.Corners)
                corners.Add(corner with { Bone0 = at[corner.Bone0], Bone1 = at[corner.Bone1], Bone2 = at[corner.Bone2], Bone3 = at[corner.Bone3] });
            foreach (var corner in piece.Order)
                order.Add(firstCorner + corner);
            foreach (var part in piece.Parts)
                parts.Add(part with { First = firstOrder + part.First });
        }

        if (order.Count == 0 || bones.Count > MostBones)
            return null;
        return new BodyShape { Corners = [.. corners], Order = [.. order], Parts = [.. parts], Bones = [.. bones], OnHead = [.. onHead], Above = [.. bones.Select(Chain)] };

        string[] Chain(string bone)
        {
            var above = new List<string>();
            for (var next = rest?.ParentOf(bone); next != null && above.Count < 64; next = rest!.ParentOf(next))
                above.Add(next);
            return [.. above];
        }
    }

    private static string NameOf(in SurfaceJob.ModelSeen seen)
    {
        var path = seen.GamePath.Length > 0 ? seen.GamePath : seen.Path;
        return path[(path.LastIndexOfAny(['/', '\\']) + 1)..];
    }

    /// <summary> What one model shows, its bones named by their places in the model. </summary>
    private sealed class Piece
    {
        public readonly MdlGeometry Model;
        public readonly bool Head;
        public readonly List<BodyCorner> Corners = [];
        public readonly List<int> Order = [];
        public readonly List<BodyPart> Parts = [];

        public Piece(SurfaceJob job, SurfaceJob.ModelSeen seen, MdlGeometry model, RaceDeform? table, float cell)
        {
            var name = NameOf(seen);
            var made = RaceDeform.KindIn(seen.GamePath) is not 0 and var kind ? kind : RaceDeform.KindIn(seen.Path);
            var steps = made != 0 && made != job.Kind ? table?.Chain(made, job.Kind) : null;
            (Model, Head) = (model, name.Contains("_fac", StringComparison.Ordinal) || name.Contains("_hir", StringComparison.Ordinal) || name.Contains("_met", StringComparison.Ordinal));
            var reshape = new RaceDeform.Matrix[steps?.Count ?? 0][];
            for (var s = 0; s < reshape.Length; s++)
                reshape[s] = Array.ConvertAll(model.Bones, bone => steps![s].For(bone, job.Bind));

            var near = new Dictionary<(int, int, int, int, int, int), int>();
            var triangles = new HashSet<(int, int, int)>();
            foreach (var mesh in model.Meshes)
            {
                if (mesh.Influences == 0 || mesh.Normals.Length == 0)
                    continue;

                var first = Order.Count;
                var placed = new int[mesh.Positions.Length];
                Array.Fill(placed, -1);
                near.Clear();
                triangles.Clear();
                if (mesh.Parts.Length == 0)
                    Take(0, mesh.Indices.Length);
                foreach (var part in mesh.Parts)
                {
                    if ((part.AttributeMask & seen.Attributes) == part.AttributeMask)
                        Take(part.Start, part.Count);
                }

                if (Order.Count > first)
                    Parts.Add(new BodyPart(first, Order.Count - first, seen.Slot, mesh.Material, name));

                void Take(int from, int count)
                {
                    for (var k = from; k + 2 < from + count; k += 3)
                    {
                        var (a, b, c) = (Corner(mesh.Indices[k]), Corner(mesh.Indices[k + 1]), Corner(mesh.Indices[k + 2]));
                        if (a == b || b == c || a == c || !triangles.Add((a, b, c)))
                            continue;
                        Order.Add(a);
                        Order.Add(b);
                        Order.Add(c);
                    }
                }

                int Corner(int v)
                {
                    if (placed[v] >= 0)
                        return placed[v];

                    var (at, facing) = Reshaped(mesh, v, reshape);
                    var uv = mesh.Uvs[v];
                    var key = (Cell(at.X, cell), Cell(at.Y, cell), Cell(at.Z, cell), Cell(uv.X, UvCell), Cell(uv.Y, UvCell), (facing.X > 0f ? 1 : 0) | (facing.Y > 0f ? 2 : 0) | (facing.Z > 0f ? 4 : 0));
                    if (near.TryGetValue(key, out var there))
                        return placed[v] = there;

                    var corner = new BodyCorner { At = at, Facing = facing, Uv = uv };
                    Carry(mesh, v, ref corner);
                    near[key] = placed[v] = Corners.Count;
                    Corners.Add(corner);
                    return placed[v];
                }
            }
        }
    }

    private static int Cell(float value, float size) => (int)MathF.Floor(Math.Clamp(value / size, -1e8f, 1e8f));

    /// <summary> Where a corner is on this kind of body, and which way it faces there. </summary>
    private static (Vector3 At, Vector3 Facing) Reshaped(MdlGeometry.Mesh mesh, int v, RaceDeform.Matrix[][] steps)
    {
        var (at, facing, first, total) = (mesh.Positions[v], mesh.Normals[v], v * mesh.Influences, 0);
        for (var k = 0; k < mesh.Influences; k++)
            total += mesh.Weights[first + k];
        foreach (var step in total > 0 ? steps : [])
        {
            var (moved, turned) = (Vector3.Zero, Vector3.Zero);
            for (var k = 0; k < mesh.Influences; k++)
            {
                if (mesh.Weights[first + k] == 0)
                    continue;
                ref readonly var matrix = ref step[mesh.BoneOf[first + k]];
                var share = mesh.Weights[first + k] / (float)total;
                moved += matrix.Apply(at) * share;
                turned += (matrix.Apply(facing) - matrix.Apply(Vector3.Zero)) * share;
            }

            (at, facing) = (moved, turned);
        }

        var length = facing.Length();
        return (at, length > 1e-6f ? facing / length : Vector3.UnitY);
    }

    /// <summary> The four bones that carry it most, with all of it between them. </summary>
    private static void Carry(MdlGeometry.Mesh mesh, int v, ref BodyCorner corner)
    {
        Span<(int Share, int Bone)> most = stackalloc (int, int)[4];
        for (var k = 0; k < mesh.Influences; k++)
        {
            (int Share, int Bone) next = (mesh.Weights[v * mesh.Influences + k], 0);
            if (next.Share == 0)
                continue;
            next.Bone = mesh.BoneOf[v * mesh.Influences + k];
            for (var i = 0; i < most.Length; i++)
            {
                if (next.Share > most[i].Share)
                    (most[i], next) = (next, most[i]);
            }
        }

        var sum = Math.Max(1, most[0].Share + most[1].Share + most[2].Share + most[3].Share);
        (corner.Bone0, corner.Bone1, corner.Bone2, corner.Bone3) = ((ushort)most[0].Bone, (ushort)most[1].Bone, (ushort)most[2].Bone, (ushort)most[3].Bone);
        (corner.Share1, corner.Share2, corner.Share3) = ((byte)(most[1].Share * 255 / sum), (byte)(most[2].Share * 255 / sum), (byte)(most[3].Share * 255 / sum));
        corner.Share0 = (byte)(255 - corner.Share1 - corner.Share2 - corner.Share3);
    }
}
