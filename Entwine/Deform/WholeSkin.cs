using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> A whole body's skin as points about 1.5 cm apart, read from every model it shows.
/// Read once per look in the background, and posed only when needed. </summary>
internal sealed class WholeSkin
{
    public const float Spacing = 0.015f;
    public const int Most = 14000, Least = 64, Influences = 4;

    public string[] Bones = [];
    public Vector3[] RestAt = [];
    public ushort[] BoneOf = [];
    public float[] Weight = [];
    public Vector3[] Local = [], LocalNormal = [];

    /// <summary> For each point, that it is of the hair's own model; empty where that is not known. </summary>
    public bool[] Hair = [];

    /// <summary> For each point, the points nearest it at rest (<see cref="AroundEach"/> of them, -1 where there are fewer): how a drop running over the skin finds its way. </summary>
    public int[] Around = [];
    public const int AroundEach = 8;

    public int Count => RestAt.Length;

    /// <summary> Made from bone capsules, not from the models (the models could not be read). </summary>
    public bool Rough { get; init; }

    /// <summary> How far apart the points are at most, at rest: <see cref="Spacing"/>, or more where a body had more skin than is kept and it was thinned out. </summary>
    public float Gap { get; init; } = Spacing;

    // This frame, in the world: every point (Posed) or only those asked for (PointAt).
    public Vector3[] Now = [], NowNormal = [];
    public bool Posed { get; private set; }
    private bool bonesReady;
    private int frame = 1;
    private int[] posedAt = [];
    private Matrix4x4[] bones = [];
    private int[] missing = [];
    private BoneRef[] refs = [];

    // The points by where they are this frame.
    private const int Cells = 16384;
    private const float Cell = 0.02f;
    private readonly int[] head = new int[Cells];
    private int[] next = [];

    /// <summary> Takes the body's bones as they are this frame (cheap); false where the body lacks every bone of them (its skeleton changed). Points are then placed as asked. </summary>
    public bool Begin(PoseEditor editor)
    {
        (Posed, bonesReady) = (false, false);
        frame++;
        if (!editor.Ready || Count == 0)
            return false;

        // Found anew each time (the editor keeps its own names): a bone missing while part of the skeleton was still loading comes back, and a skeleton
        // that changed is followed.
        if (refs.Length != Bones.Length)
            refs = new BoneRef[Bones.Length];
        for (var b = 0; b < Bones.Length; b++)
            refs[b] = editor.Find(Bones[b]);

        if (bones.Length != Bones.Length)
            (bones, missing) = (new Matrix4x4[Bones.Length], new int[Bones.Length]);
        if (Now.Length != Count)
            (Now, NowNormal, next, posedAt) = (new Vector3[Count], new Vector3[Count], new int[Count], new int[Count]);

        var root = Matrix4x4.CreateScale(editor.RootScale) * Matrix4x4.CreateFromQuaternion(editor.RootRotation) * Matrix4x4.CreateTranslation(editor.RootPosition);
        var any = false;
        for (var b = 0; b < Bones.Length; b++)
        {
            if (!refs[b].Valid || !editor.TryGet(refs[b], out var x))
            {
                // Gone for a moment (part of the skeleton loading again): where it was last, for about a second, so the drops on it stay; then nothing.
                if (++missing[b] > 60)
                    bones[b] = new Matrix4x4();
                continue;
            }

            missing[b] = 0;

            bones[b] = Matrix4x4.CreateScale(x.Scale) * Matrix4x4.CreateFromQuaternion(x.Rot) * Matrix4x4.CreateTranslation(x.Pos) * root;
            any = true;
        }

        if (!any)
        {
            return false;
        }

        bonesReady = true;
        return true;
    }

    /// <summary> Every point placed and sorted by where it is: what flying drops need to find the skin they meet. </summary>
    public void PoseAll()
    {
        if (!bonesReady)
            return;

        for (var v = 0; v < Count; v++)
            Place(v);

        Array.Fill(head, -1);
        for (var v = 0; v < Count; v++)
        {
            if (!float.IsFinite(Now[v].X))
                continue;

            var slot = Slot(Now[v]);
            next[v] = head[slot];
            head[slot] = v;
        }

        Posed = true;
    }

    /// <summary> The bone (in <see cref="Bones"/>) that carries most of a point; -1 for none. </summary>
    public int MainBone(int v)
    {
        var (best, bone) = (0f, -1);
        for (var k = 0; k < Influences; k++)
        {
            var slot = v * Influences + k;
            if (slot < Weight.Length && Weight[slot] > best)
                (best, bone) = (Weight[slot], BoneOf[slot]);
        }

        return bone;
    }

    /// <summary> Where one point is this frame and which way the skin faces there; false where its bones are gone. </summary>
    public bool PointAt(int v, out Vector3 at, out Vector3 normal)
    {
        (at, normal) = (default, Vector3.UnitY);
        if (!bonesReady || v < 0 || v >= Count)
            return false;

        if (posedAt[v] != frame)
            Place(v);
        (at, normal) = (Now[v], NowNormal[v]);
        return float.IsFinite(at.X);
    }

    private void Place(int v)
    {
        posedAt[v] = frame;
        var at = Vector3.Zero;
        var normal = Vector3.Zero;
        var total = 0f;
        for (var k = 0; k < Influences; k++)
        {
            var slot = v * Influences + k;
            var w = Weight[slot];
            if (w <= 0f)
                continue;

            ref readonly var m = ref bones[BoneOf[slot]];
            if (m.M44 == 0f)
                continue;

            at += Vector3.Transform(Local[slot], m) * w;
            normal += Vector3.TransformNormal(LocalNormal[slot], m) * w;
            total += w;
        }

        if (total > 1e-4f)
        {
            Now[v] = at / total;
            var length = normal.Length();
            NowNormal[v] = length > 1e-6f ? normal / length : Vector3.UnitY;
        }
        else
        {
            Now[v] = new Vector3(float.NaN);
            NowNormal[v] = Vector3.UnitY;
        }
    }

    /// <summary> From one point over its neighbours toward a place on the skin: the point nearest it that the walk comes to (a few steps at most). </summary>
    public int Toward(int from, Vector3 target)
    {
        if (!PointAt(from, out var at, out _) || Around.Length != Count * AroundEach)
            return from;

        var best = from;
        var bestDistance = Vector3.DistanceSquared(at, target);
        for (var step = 0; step < 4; step++)
        {
            var moved = false;
            var here = best;
            for (var k = 0; k < AroundEach; k++)
            {
                var v = Around[here * AroundEach + k];
                if (v < 0)
                    break;

                if (!PointAt(v, out var p, out _))
                    continue;

                var d = Vector3.DistanceSquared(p, target);
                if (d < bestDistance)
                    (best, bestDistance, moved) = (v, d, true);
            }

            if (!moved)
                break;
        }

        return best;
    }

    /// <summary> The first point a drop of this size meets on its way, coming at the skin from outside; -1 for none. </summary>
    public int Hit(Vector3 from, Vector3 to, float radius, out float along) => Hit(from, to, radius, out along, null, 0);

    /// <summary> As <see cref="Hit(Vector3, Vector3, float, out float)"/>, going through the points marked with any of <paramref name="skipBits"/> in <paramref name="skip"/>. </summary>
    public int Hit(Vector3 from, Vector3 to, float radius, out float along, byte[]? skip, byte skipBits)
    {
        along = 0f;
        if (!Posed)
            return -1;

        var way = to - from;
        var length = way.Length();
        var steps = Math.Clamp((int)MathF.Ceiling(length / (Cell * 0.5f)), 1, 24);
        var reach = radius + Gap * 0.6f;
        for (var s = 1; s <= steps; s++)
        {
            var t = s / (float)steps;
            var p = from + way * t;
            var best = -1;
            var bestDistance = reach * reach;
            var (cx, cy, cz) = CellOf(p);
            var span = Math.Clamp((int)MathF.Ceiling(reach / Cell), 1, 3);
            for (var dx = -span; dx <= span; dx++)
            for (var dy = -span; dy <= span; dy++)
            for (var dz = -span; dz <= span; dz++)
            {
                for (var v = head[Hash(cx + dx, cy + dy, cz + dz)]; v >= 0; v = next[v])
                {
                    var d = p - Now[v];
                    var distance = d.LengthSquared();
                    if (distance >= bestDistance || (skip != null && v < skip.Length && (skip[v] & skipBits) != 0))
                        continue;

                    // Only from the outside of the skin: a drop under the skin of a part it came out past goes on.
                    var height = Vector3.Dot(d, NowNormal[v]);
                    if (height > radius || Vector3.Dot(from - Now[v], NowNormal[v]) < -Gap)
                        continue;

                    (best, bestDistance) = (v, distance);
                }
            }

            if (best >= 0)
            {
                along = t;
                return best;
            }
        }

        return -1;
    }

    /// <summary> The point nearest a place within a distance (no more than a cell and a half); -1 for none. </summary>
    public int Nearest(Vector3 at, float within) => Nearest(at, within, Vector3.Zero, false, null, 0);

    /// <summary> As <see cref="Nearest(Vector3, float)"/>, among the points whose skin faces about the way given. </summary>
    public int Nearest(Vector3 at, float within, Vector3 facing) => Nearest(at, within, facing, true, null, 0);

    /// <summary> As <see cref="Nearest(Vector3, float, Vector3)"/>, leaving out the points marked with any of <paramref name="skipBits"/> in <paramref name="skip"/>. </summary>
    public int Nearest(Vector3 at, float within, Vector3 facing, byte[]? skip, byte skipBits) => Nearest(at, within, facing, true, skip, skipBits);

    private int Nearest(Vector3 at, float within, Vector3 facing, bool byFacing, byte[]? skip, byte skipBits)
    {
        if (!Posed)
            return -1;

        var best = -1;
        var bestDistance = within * within;
        var (cx, cy, cz) = CellOf(at);
        var reach = Math.Clamp((int)MathF.Ceiling(within / Cell), 1, 3);
        for (var dx = -reach; dx <= reach; dx++)
        for (var dy = -reach; dy <= reach; dy++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            for (var v = head[Hash(cx + dx, cy + dy, cz + dz)]; v >= 0; v = next[v])
            {
                var distance = Vector3.DistanceSquared(at, Now[v]);
                if (distance < bestDistance && (!byFacing || Vector3.Dot(NowNormal[v], facing) >= 0.3f) && (skip == null || v >= skip.Length || (skip[v] & skipBits) == 0))
                    (best, bestDistance) = (v, distance);
            }
        }

        return best;
    }

    /// <summary> How deep a place is under the skin around it, at most "deepest"; 0 when it is not under.
    /// Ignores the far side of the same thin part (a lip, an ear), but not another part pressed against it. </summary>
    public float Under(Vector3 at, Vector3 facing, float deepest, int own, byte[]? skip, byte skipBits)
    {
        if (!Posed)
            return 0f;

        var ownPart = own >= 0 && own < Count ? PartOf(own) : -1;
        var side = Gap * 0.75f;
        var within = side + deepest;
        var under = 0f;
        var (cx, cy, cz) = CellOf(at);
        var reach = Math.Clamp((int)MathF.Ceiling(within / Cell), 1, 3);
        for (var dx = -reach; dx <= reach; dx++)
        for (var dy = -reach; dy <= reach; dy++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            for (var v = head[Hash(cx + dx, cy + dy, cz + dz)]; v >= 0; v = next[v])
            {
                var d = at - Now[v];
                var distance = d.LengthSquared();
                if (distance > within * within || (skip != null && v < skip.Length && (skip[v] & skipBits) != 0))
                    continue;

                // The far side of the piece's own part; every far side where its part is not known.
                if (Vector3.Dot(NowNormal[v], facing) < -0.5f && (ownPart < 0 || parts[v] == ownPart))
                    continue;

                var height = Vector3.Dot(d, NowNormal[v]);
                if (height < 0f && -height <= deepest && -height > under && distance - height * height < side * side)
                    under = -height;
            }
        }

        return under;
    }

    // Each point's part, made the first time it is asked for.
    private int[] parts = [];

    /// <summary> Which body part a skin point is on: the bone that carries most of it. The whole head counts as one part.
    /// -1 for none. </summary>
    public int PartOf(int v)
    {
        if (parts.Length != Count)
        {
            var ofBone = new int[Bones.Length];
            for (var b = 0; b < Bones.Length; b++)
                ofBone[b] = IsHead(Bones[b]) ? Bones.Length : b;

            var made = new int[Count];
            for (var p = 0; p < made.Length; p++)
            {
                var bone = MainBone(p);
                made[p] = bone >= 0 && bone < ofBone.Length ? ofBone[bone] : -1;
            }

            parts = made;
        }

        return v >= 0 && v < parts.Length ? parts[v] : -1;
    }

    private static bool IsHead(string bone)
        => bone.StartsWith("j_kao", StringComparison.Ordinal) || bone.StartsWith("j_f_", StringComparison.Ordinal) || bone.StartsWith("j_mimi", StringComparison.Ordinal)
           || bone.StartsWith("j_zer", StringComparison.Ordinal);

    // The points by where they lie at rest, and a key per bone by its name: made once, the first time cum kept on an older read of the body looks for its
    // place on this one.
    private int[] restHead = [], restNext = [], boneKeys = [];

    /// <summary> A key for the bone that carries most of a point, the same on every read of the body's skin (made from the bone's name); 0 for none. </summary>
    public int BoneKeyOf(int v)
    {
        if (boneKeys.Length != Bones.Length)
        {
            var keys = new int[Bones.Length];
            for (var b = 0; b < Bones.Length; b++)
                keys[b] = NameKey(Bones[b]);
            boneKeys = keys;
        }

        var bone = v >= 0 && v < Count ? MainBone(v) : -1;
        return bone >= 0 && bone < boneKeys.Length ? boneKeys[bone] : 0;
    }

    /// <summary> The point nearest a place at rest within a distance (no more than two cells), one carried by the bone of <paramref name="boneKey"/> first; -1 for none. </summary>
    public int NearestAtRest(Vector3 rest, float within, int boneKey)
    {
        if (Count == 0)
            return -1;

        if (restHead.Length != Cells || restNext.Length != Count)
        {
            var (head, next) = (new int[Cells], new int[Count]);
            Array.Fill(head, -1);
            for (var v = 0; v < Count; v++)
            {
                if (!float.IsFinite(RestAt[v].X + RestAt[v].Y + RestAt[v].Z))
                    continue;

                var slot = Slot(RestAt[v]);
                next[v] = head[slot];
                head[slot] = v;
            }

            (restHead, restNext) = (head, next);
        }

        var (best, bestDistance, any, anyDistance) = (-1, within * within, -1, within * within);
        var (cx, cy, cz) = CellOf(rest);
        var reach = Math.Clamp((int)MathF.Ceiling(within / Cell), 1, 2);
        for (var dx = -reach; dx <= reach; dx++)
        for (var dy = -reach; dy <= reach; dy++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            for (var v = restHead[Hash(cx + dx, cy + dy, cz + dz)]; v >= 0; v = restNext[v])
            {
                var distance = Vector3.DistanceSquared(rest, RestAt[v]);
                if (distance < anyDistance)
                    (any, anyDistance) = (v, distance);
                if (distance < bestDistance && boneKey != 0 && BoneKeyOf(v) == boneKey)
                    (best, bestDistance) = (v, distance);
            }
        }

        return best >= 0 ? best : any;
    }

    /// <summary> A number for a bone's name, the same in every run. </summary>
    private static int NameKey(string name)
    {
        var hash = 2166136261u;
        foreach (var c in name)
            hash = (hash ^ c) * 16777619u;
        return (int)(hash | 1u);
    }

    private static (int, int, int) CellOf(Vector3 p) => ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Y / Cell), (int)MathF.Floor(p.Z / Cell));

    private static int Slot(Vector3 p)
    {
        var (x, y, z) = CellOf(p);
        return Hash(x, y, z);
    }

    private static int Hash(int x, int y, int z) => (int)((uint)(x * 73856093 ^ y * 19349663 ^ z * 83492791) % Cells);

    /// <summary> For each point the nearest others at rest, within a few centimetres: <see cref="AroundEach"/> per point, -1 for none. </summary>
    public static int[] AroundOf(Vector3[] rest, float gap = Spacing)
    {
        var reach = MathF.Max(gap, Spacing) * 2.5f;
        var around = new int[rest.Length * AroundEach];
        Array.Fill(around, -1);
        var grid = new Dictionary<(int, int, int), List<int>>();
        (int, int, int) Key(Vector3 p) => ((int)MathF.Floor(p.X / reach), (int)MathF.Floor(p.Y / reach), (int)MathF.Floor(p.Z / reach));
        for (var v = 0; v < rest.Length; v++)
        {
            var key = Key(rest[v]);
            if (!grid.TryGetValue(key, out var list))
                grid[key] = list = new List<int>(4);
            list.Add(v);
        }

        Span<int> best = stackalloc int[AroundEach];
        Span<float> bestDistance = stackalloc float[AroundEach];
        for (var v = 0; v < rest.Length; v++)
        {
            best.Fill(-1);
            bestDistance.Fill(reach * reach);
            var (x, y, z) = Key(rest[v]);
            for (var dx = -1; dx <= 1; dx++)
            for (var dy = -1; dy <= 1; dy++)
            for (var dz = -1; dz <= 1; dz++)
            {
                if (!grid.TryGetValue((x + dx, y + dy, z + dz), out var list))
                    continue;

                foreach (var u in list)
                {
                    if (u == v)
                        continue;

                    var d = Vector3.DistanceSquared(rest[u], rest[v]);
                    if (d >= bestDistance[AroundEach - 1])
                        continue;

                    var k = AroundEach - 1;
                    while (k > 0 && bestDistance[k - 1] > d)
                    {
                        (best[k], bestDistance[k]) = (best[k - 1], bestDistance[k - 1]);
                        k--;
                    }

                    (best[k], bestDistance[k]) = (u, d);
                }
            }

            best.CopyTo(around.AsSpan(v * AroundEach, AroundEach));
        }

        return around;
    }

    /// <summary> Rough skin from capsules round a body's bones, for a body whose models could not be read: the bones as they are now count as at rest. </summary>
    public static WholeSkin? FromCapsules(PoseEditor editor)
    {
        if (!editor.Ready)
            return null;

        var bones = new List<string>();
        var rests = new List<Xform>();
        var at = new List<Vector3>();
        var (boneOf, weight, local, localNormal) = (new List<ushort>(), new List<float>(), new List<Vector3>(), new List<Vector3>());
        foreach (var (a, b, radius) in Capsules)
        {
            var ra = editor.Find(a);
            if (!ra.Valid || !editor.TryGet(ra, out var xa))
                continue;

            Vector3 end;
            if (b.Length == 0)
            {
                end = xa.Pos + Vector3.Transform(new Vector3(0f, radius, 0f), xa.Rot);
            }
            else
            {
                var rb = editor.Find(b);
                if (!rb.Valid || !editor.TryGet(rb, out var xb))
                    continue;
                end = xb.Pos;
            }

            var known = bones.IndexOf(a);
            if (known < 0)
            {
                known = bones.Count;
                bones.Add(a);
                rests.Add(xa);
            }

            var axis = end - xa.Pos;
            var length = axis.Length();
            var dir = length > 1e-4f ? axis / length : Vector3.UnitY;
            var one = Vector3.Normalize(MathF.Abs(dir.Y) < 0.9f ? Vector3.Cross(dir, Vector3.UnitY) : Vector3.Cross(dir, Vector3.UnitX));
            var two = Vector3.Cross(dir, one);
            // In model space, as the points are: the root's scale comes in once, where the points are posed.
            var r = radius;
            var rings = Math.Max(1, (int)MathF.Ceiling(length / Spacing));
            var around = Math.Clamp((int)MathF.Ceiling(2f * MathF.PI * r / Spacing), 6, 32);
            for (var i = 0; i <= rings; i++)
            {
                var c = xa.Pos + axis * (i / (float)rings);
                for (var k = 0; k < around; k++)
                {
                    var angle = 2f * MathF.PI * k / around;
                    var n = one * MathF.Cos(angle) + two * MathF.Sin(angle);
                    var p = c + n * r;
                    var rest = rests[known];
                    at.Add(p);
                    boneOf.AddRange([(ushort)known, 0, 0, 0]);
                    weight.AddRange([1f, 0f, 0f, 0f]);
                    local.AddRange([Vector3.Transform(p - rest.Pos, Quaternion.Conjugate(rest.Rot)) / rest.Scale, Vector3.Zero, Vector3.Zero, Vector3.Zero]);
                    localNormal.AddRange([Vector3.Transform(n, Quaternion.Conjugate(rest.Rot)), Vector3.Zero, Vector3.Zero, Vector3.Zero]);
                }
            }
        }

        if (at.Count < Least)
            return null;

        var restAt = at.ToArray();
        return new WholeSkin
        {
            Rough = true, Bones = bones.ToArray(), RestAt = restAt, BoneOf = boneOf.ToArray(), Weight = weight.ToArray(), Local = local.ToArray(),
            LocalNormal = localNormal.ToArray(), Around = AroundOf(restAt),
        };
    }

    /// <summary> The capsules of rough skin: from one bone to the next (none: a ball that far up the first), and how thick, in metres on a body of usual size. </summary>
    private static readonly (string A, string B, float Radius)[] Capsules =
    [
        ("j_kosi", "j_sebo_a", 0.13f), ("j_sebo_a", "j_sebo_b", 0.12f), ("j_sebo_b", "j_sebo_c", 0.12f), ("j_sebo_c", "j_kubi", 0.09f), ("j_kubi", "j_kao", 0.05f),
        ("j_kao", "", 0.1f), ("j_ude_a_l", "j_ude_b_l", 0.045f), ("j_ude_a_r", "j_ude_b_r", 0.045f), ("j_ude_b_l", "j_te_l", 0.04f), ("j_ude_b_r", "j_te_r", 0.04f),
        ("j_asi_a_l", "j_asi_b_l", 0.075f), ("j_asi_a_r", "j_asi_b_r", 0.075f), ("j_asi_b_l", "j_asi_c_l", 0.05f), ("j_asi_b_r", "j_asi_c_r", 0.05f),
        ("j_asi_c_l", "j_asi_d_l", 0.045f), ("j_asi_c_r", "j_asi_d_r", 0.045f), ("j_mune_l", "", 0.07f), ("j_mune_r", "", 0.07f),
    ];
}

/// <summary> Gathers the skin of a body's models for <see cref="WholeSkin"/>, keeping one point per little cube of space. Runs in the background. </summary>
internal sealed class WholeSkinBuilder
{
    private readonly record struct Kept(Vector3 At, Vector3 Normal, string[] Bones, float[] Shares, bool Hair);

    private readonly Dictionary<(int, int, int), int> cells = new();
    private readonly List<Kept> kept = new();

    public int Count => kept.Count;

    /// <summary> Adds what one model shows, reshaped as the game reshapes it for this kind of body. Where <paramref name="hair"/> and skin are in one cell, the skin is kept. </summary>
    public void Add(MdlGeometry model, uint enabledAttributes, IReadOnlyList<RaceDeform.Step>? reshape, BindPose? skeleton, bool hair = false)
    {
        RaceDeform.Matrix[][]? matrices = null;
        if (reshape is { Count: > 0 })
        {
            matrices = new RaceDeform.Matrix[reshape.Count][];
            for (var s = 0; s < reshape.Count; s++)
            {
                matrices[s] = new RaceDeform.Matrix[model.Bones.Length];
                for (var b = 0; b < model.Bones.Length; b++)
                    matrices[s][b] = reshape[s].For(model.Bones[b], skeleton);
            }
        }

        foreach (var mesh in model.Meshes)
        {
            if (mesh.Influences == 0 || mesh.Positions.Length == 0)
                continue;

            var used = new bool[mesh.Positions.Length];
            var normals = new Vector3[mesh.Positions.Length];
            void Triangles(int first, int count)
            {
                for (var k = first; k + 2 < first + count && k + 2 < mesh.Indices.Length; k += 3)
                {
                    int a = mesh.Indices[k], b = mesh.Indices[k + 1], c = mesh.Indices[k + 2];
                    if (a >= used.Length || b >= used.Length || c >= used.Length)
                        continue;

                    (used[a], used[b], used[c]) = (true, true, true);
                    var face = Vector3.Cross(mesh.Positions[b] - mesh.Positions[a], mesh.Positions[c] - mesh.Positions[a]);
                    if (!float.IsFinite(face.X + face.Y + face.Z))
                        continue;
                    normals[a] += face;
                    normals[b] += face;
                    normals[c] += face;
                }
            }

            if (mesh.Parts.Length == 0)
                Triangles(0, mesh.Indices.Length);
            foreach (var part in mesh.Parts)
            {
                if ((part.AttributeMask & enabledAttributes) == part.AttributeMask)
                    Triangles(part.Start, part.Count);
            }

            for (var v = 0; v < used.Length && kept.Count < WholeSkin.Most * 6; v++)
            {
                if (!used[v] || normals[v].LengthSquared() < 1e-14f)
                    continue;

                var at = v * mesh.Influences;
                var total = 0;
                for (var k = 0; k < mesh.Influences; k++)
                    total += mesh.Weights[at + k];
                if (total <= 0)
                    continue;

                var position = mesh.Positions[v];
                if (matrices != null)
                {
                    foreach (var step in matrices)
                    {
                        var moved = Vector3.Zero;
                        for (var k = 0; k < mesh.Influences; k++)
                        {
                            int weight = mesh.Weights[at + k];
                            int bone = mesh.BoneOf[at + k];
                            if (weight > 0 && bone < step.Length)
                                moved += step[bone].Apply(position) * (weight / (float)total);
                        }

                        position = moved;
                    }
                }

                if (!float.IsFinite(position.X + position.Y + position.Z))
                    continue;

                var key = ((int)MathF.Floor(position.X / WholeSkin.Spacing), (int)MathF.Floor(position.Y / WholeSkin.Spacing), (int)MathF.Floor(position.Z / WholeSkin.Spacing));
                var taken = cells.TryGetValue(key, out var there);
                if (taken && (hair || !kept[there].Hair))
                    continue;

                var carriers = new List<string>(mesh.Influences);
                var shares = new List<float>(mesh.Influences);
                for (var k = 0; k < mesh.Influences; k++)
                {
                    int bone = mesh.BoneOf[at + k];
                    if (bone == MdlGeometry.NoBone || bone >= model.Bones.Length || mesh.Weights[at + k] == 0)
                        continue;

                    var known = carriers.IndexOf(model.Bones[bone]);
                    if (known >= 0)
                    {
                        shares[known] += mesh.Weights[at + k] / (float)total;
                    }
                    else
                    {
                        carriers.Add(model.Bones[bone]);
                        shares.Add(mesh.Weights[at + k] / (float)total);
                    }
                }

                if (carriers.Count == 0)
                    continue;

                var point = new Kept(position, Vector3.Normalize(normals[v]), carriers.ToArray(), shares.ToArray(), hair);
                if (taken)
                {
                    kept[there] = point;
                    continue;
                }

                cells[key] = kept.Count;
                kept.Add(point);
            }
        }
    }

    /// <summary> The skin gathered, against the skeleton at rest; null where there is too little of it. </summary>
    public WholeSkin? Build(BindPose bind)
    {
        // Thinned out evenly where a body has more skin than is kept: one point to each cell of a coarser grid, so that no part of it is left out or striped.
        var gap = WholeSkin.Spacing;
        var picked = new List<int>(Math.Min(kept.Count, WholeSkin.Most));
        if (kept.Count > WholeSkin.Most)
        {
            gap = WholeSkin.Spacing * MathF.Sqrt(kept.Count / (float)WholeSkin.Most);
            var coarse = new Dictionary<(int, int, int), int>();
            for (var v = 0; v < kept.Count; v++)
            {
                var p = kept[v].At;
                var key = ((int)MathF.Floor(p.X / gap), (int)MathF.Floor(p.Y / gap), (int)MathF.Floor(p.Z / gap));
                if (coarse.TryAdd(key, picked.Count))
                    picked.Add(v);
                else if (kept[picked[coarse[key]]].Hair && !kept[v].Hair)
                    picked[coarse[key]] = v;
            }

            if (picked.Count > WholeSkin.Most)
            {
                var all = picked;
                picked = new List<int>(WholeSkin.Most);
                for (var k = 0; k < WholeSkin.Most; k++)
                    picked.Add(all[(int)((long)k * all.Count / WholeSkin.Most)]);
            }
        }
        else
        {
            for (var v = 0; v < kept.Count; v++)
                picked.Add(v);
        }

        var bones = new List<string>();
        var rests = new List<Xform>();
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        var at = new List<Vector3>();
        var (boneOf, weight, local, localNormal) = (new List<ushort>(), new List<float>(), new List<Vector3>(), new List<Vector3>());
        var hair = new List<bool>();
        Span<int> order = stackalloc int[16];
        var (outward, inward) = (0, 0);
        foreach (var v in picked)
        {
            var vertex = kept[v];
            var carried = Math.Min(vertex.Bones.Length, order.Length);
            for (var k = 0; k < carried; k++)
                order[k] = k;
            for (var k = 1; k < carried; k++)
            {
                for (var j = k; j > 0 && vertex.Shares[order[j]] > vertex.Shares[order[j - 1]]; j--)
                    (order[j], order[j - 1]) = (order[j - 1], order[j]);
            }

            var from = boneOf.Count;
            var total = 0f;
            for (var k = 0; k < carried && boneOf.Count - from < WholeSkin.Influences; k++)
            {
                var name = vertex.Bones[order[k]];
                var share = vertex.Shares[order[k]];
                if (!(share > 0f))
                    continue;

                if (!index.TryGetValue(name, out var known))
                {
                    if (!bind.TryGetRest(name, out var rest))
                        continue;

                    known = bones.Count;
                    index[name] = known;
                    bones.Add(name);
                    rests.Add(rest);
                }

                var bone = rests[known];
                var back = Quaternion.Conjugate(bone.Rot);
                var scale = new Vector3(Safe(bone.Scale.X), Safe(bone.Scale.Y), Safe(bone.Scale.Z));
                boneOf.Add((ushort)known);
                weight.Add(share);
                local.Add(Vector3.Transform(vertex.At - bone.Pos, back) / scale);
                localNormal.Add(Vector3.Transform(vertex.Normal, back) * scale);
                total += share;
            }

            if (total < 0.5f)
            {
                var extra = boneOf.Count - from;
                boneOf.RemoveRange(from, extra);
                weight.RemoveRange(from, extra);
                local.RemoveRange(from, extra);
                localNormal.RemoveRange(from, extra);
                continue;
            }

            while (boneOf.Count - from < WholeSkin.Influences)
            {
                boneOf.Add(0);
                weight.Add(0f);
                local.Add(Vector3.Zero);
                localNormal.Add(Vector3.Zero);
            }

            // Which way the skin faces, against the bone that carries the point most: away from it on almost all of a body.
            if (Vector3.Dot(vertex.Normal, vertex.At - rests[boneOf[from]].Pos) >= 0f)
                outward++;
            else
                inward++;

            at.Add(vertex.At);
            hair.Add(vertex.Hair);
        }

        if (at.Count < WholeSkin.Least)
            return null;

        // Faces wound the other way round give normals into the body: then nothing could land. Turned round where most point inward.
        if (inward > outward)
        {
            for (var k = 0; k < localNormal.Count; k++)
                localNormal[k] = -localNormal[k];
        }

        var restAt = at.ToArray();
        return new WholeSkin
        {
            Bones = bones.ToArray(), RestAt = restAt, BoneOf = boneOf.ToArray(), Weight = weight.ToArray(), Local = local.ToArray(), LocalNormal = localNormal.ToArray(),
            Hair = hair.ToArray(), Around = WholeSkin.AroundOf(restAt, gap), Gap = gap,
        };
    }

    private static float Safe(float scale) => MathF.Abs(scale) > 1e-4f && float.IsFinite(scale) ? scale : 1f;
}
