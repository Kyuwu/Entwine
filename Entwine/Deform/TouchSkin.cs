using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> One body's real skin for hands: what palms rest on, fingers close on and arms stay out of.
/// Posed only where a hand is. World positions, in metres. </summary>
internal sealed class TouchSkin
{
    /// <summary> How wide each point's plane counts round it, in metres on a body of usual size: about how far apart the points are. </summary>
    public const float Kernel = 0.016f;

    /// <summary> How far round a point the skin is looked for, in metres on a body of usual size: further from any skin than this counts as outside. </summary>
    public const float Reach = 0.08f;

    /// <summary> How far a point of the skin can be from where its own bone alone would carry it, in metres on a body of usual size (the others that carry it). </summary>
    private const float Spread = 0.05f;

    /// <summary> Which arm's skin a question leaves out: the body's left arm, its right arm, or both. </summary>
    public const int SkipLeft = 1, SkipRight = 2, SkipArms = SkipLeft | SkipRight;

    /// <summary> And with the head left out: its face, hair, ears and what is worn on it. </summary>
    public const int SkipHead = 4;

    /// <summary> And with only the hair left out: the face, the jaw and the neck stay. </summary>
    public const int SkipHair = 8;
    private const int Marks = SkipArms | SkipHead | SkipHair;

    public readonly WholeSkin Skin;

    // At rest, worked out once: the bone that carries each point the most, the points sorted into patches of one bone each, and which bones are of an arm.
    private readonly ushort[] main;
    private readonly int[] order;
    private readonly Patch[] patches;
    private readonly byte[] armOf;

    /// <summary> Per bone: it is of the head, its face, hair, ears or what is worn on it. </summary>
    private readonly bool[] headOf;

    /// <summary> Per bone: it is of what hangs loose from the body, a tail or a skirt. </summary>
    private readonly bool[] looseOf;

    // What each point is posed from, in the order of the patches too: point i's are carries[carryFrom[i] .. carryFrom[i + 1]].
    private readonly Carry[] carries;
    private readonly int[] carryFrom;

    /// <summary> One bone that carries a point: where the point is and faces in that bone's own space, and how much the bone counts. </summary>
    private readonly record struct Carry(Vector3 At, float Weight, Vector3 Normal, int Bone);

    /// <summary> A small piece of skin on one bone (order[Start .. End]): its middle in the bone's own space, and how far its points lie from that. </summary>
    private readonly record struct Patch(int Bone, int Start, int End, Vector3 Middle, float Reach);

    /// <summary> About how wide a patch is, in metres: small enough that a hand's look poses little more than what is round it. </summary>
    private const float PatchWide = 0.07f;

    // This frame.
    private long frame = long.MinValue;
    private PoseEditor? editor;
    private Matrix4x4[] bones = [];
    private float[] boneScale = [];
    private bool[] boneOk = [];
    private readonly bool[] patchPosed;
    private readonly Posed[] posed;
    private float size = 1f;
    private bool ready;

    // The points posed this frame, by where they are.
    private const int Cells = 16384;
    private readonly int[] head = new int[Cells];
    private float cell = CellWide;

    /// <summary> How wide a cell is, in metres on a body of usual size. </summary>
    private const float CellWide = 0.04f;

    /// <summary> One point as posed: where, the next one in its slot, its facing, and its cell with the arm it is of in the two lowest bits. All a question reads, side by side. </summary>
    private struct Posed
    {
        public Vector3 At;
        public int Next;
        public Vector3 Normal;
        public int Cell;
    }

    /// <summary> A cell some cells on from the one a point is in, and how far off it is at the least, squared, in cells. </summary>
    private readonly record struct Beside(int X, int Y, int Z, float Least);

    /// <summary> The cells round the one a point is in, for each eighth of that cell the point can be in, the nearest first: what is found in those leaves the rest out. </summary>
    private static readonly Beside[][] Round = MakeRound();

    private static Beside[][] MakeRound()
    {
        const float most = Reach / CellWide;
        var span = (int)MathF.Ceiling(most);
        var round = new Beside[8][];
        for (var eighth = 0; eighth < 8; eighth++)
        {
            var (upX, upY, upZ) = ((eighth & 1) != 0, (eighth & 2) != 0, (eighth & 4) != 0);
            var cells = new List<Beside>();
            for (var x = -span; x <= span; x++)
            for (var y = -span; y <= span; y++)
            for (var z = -span; z <= span; z++)
            {
                var least = new Vector3(Least(x, upX), Least(y, upY), Least(z, upZ)).LengthSquared();
                if (least <= most * most)
                    cells.Add(new Beside(x, y, z, least));
            }

            round[eighth] = [.. cells.OrderBy(c => c.Least).ThenBy(c => c.X * c.X + c.Y * c.Y + c.Z * c.Z)];
        }

        return round;

        // The point is in the upper or the lower half of its cell along this way.
        static float Least(int on, bool upper) => on == 0 ? 0f : on > 0 ? on - (upper ? 1f : 0.5f) : (upper ? 0.5f : 0f) - on - 1f;
    }

    // Spheres already posed this frame, so that the same question again costs nothing.
    private readonly Vector4[] done = new Vector4[8];
    private int doneCount;

    // Scratch for one question: the points near it and how far they are.
    private readonly int[] near = new int[512];
    private readonly float[] nearDistance = new float[512];

    public TouchSkin(WholeSkin skin)
    {
        Skin = skin;
        var count = skin.Count;
        var boneCount = skin.Bones.Length;
        main = new ushort[count];
        posed = new Posed[count];
        armOf = new byte[boneCount];
        headOf = new bool[boneCount];
        looseOf = new bool[boneCount];
        var keys = new ulong[count];
        var local = new Vector3[count];
        for (var v = 0; v < count; v++)
        {
            var (best, weight) = (0, -1f);
            for (var k = 0; k < WholeSkin.Influences; k++)
            {
                var slot = v * WholeSkin.Influences + k;
                if (skin.Weight[slot] > weight)
                    (best, weight) = (k, skin.Weight[slot]);
            }

            var slotBest = v * WholeSkin.Influences + best;
            var bone = skin.BoneOf[slotBest];
            main[v] = bone;
            var at = local[v] = skin.Local[slotBest];

            // Bone, patch and point in one number: sorting plain numbers is quick, and this is done in the frame a body's clothes change.
            keys[v] = (ulong)bone << 47 | Step(at.X) << 38 | Step(at.Y) << 29 | Step(at.Z) << 20 | (uint)v;
        }

        Array.Sort(keys);
        order = new int[count];
        for (var i = 0; i < count; i++)
            order[i] = (int)(keys[i] & 0xFFFFF);
        var pieces = new List<Patch>();
        for (var from = 0; from < count;)
        {
            var to = from + 1;
            while (to < count && keys[to] >> 20 == keys[from] >> 20)
                to++;

            var middle = Vector3.Zero;
            for (var i = from; i < to; i++)
                middle += local[order[i]] / (to - from);
            var far = 0f;
            for (var i = from; i < to; i++)
                far = MathF.Max(far, Vector3.Distance(local[order[i]], middle));
            if (float.IsFinite(far))
                pieces.Add(new Patch((int)(keys[from] >> 47), from, to, middle, far));
            from = to;
        }

        // Read one after the other when a patch is posed: from the skin's own order it took three times as long.
        var kept = new List<Carry>(count * 2);
        carryFrom = new int[count + 1];
        for (var i = 0; i < count; i++)
        {
            for (var slot = order[i] * WholeSkin.Influences; slot < (order[i] + 1) * WholeSkin.Influences; slot++)
            {
                if (skin.Weight[slot] > 0f && skin.BoneOf[slot] < boneCount)
                    kept.Add(new Carry(skin.Local[slot], skin.Weight[slot], skin.LocalNormal[slot], skin.BoneOf[slot]));
            }

            carryFrom[i + 1] = kept.Count;
        }

        carries = [.. kept];
        patches = [.. pieces];
        patchPosed = new bool[patches.Length];

        static ulong Step(float at) => float.IsFinite(at) ? (ulong)(Math.Clamp(MathF.Floor(at / PatchWide), -200f, 200f) + 200f) : 511UL;

        for (var b = 0; b < boneCount; b++)
            (armOf[b], headOf[b], looseOf[b]) = (ArmSide(skin.Bones[b]), OfHead(skin.Bones[b]), HangsLoose(skin.Bones[b]));
    }

    /// <summary> Makes a skin of two points: what every skin shares is then worked out, and the first body's own does not take that time in a frame. </summary>
    public static void WarmUp()
    {
        const int slots = 2 * WholeSkin.Influences;
        _ = new TouchSkin(new WholeSkin
        {
            Bones = ["j_kosi"], RestAt = new Vector3[2], BoneOf = new ushort[slots], Weight = new float[slots], Local = new Vector3[slots], LocalNormal = new Vector3[slots], Around = [], Gap = Kernel,
        });
    }

    /// <summary> Which arm a bone is of, as <see cref="SkipLeft"/> or <see cref="SkipRight"/>; 0 for a bone of no arm (the collarbone counts as the shoulders'). </summary>
    public static byte ArmSide(string bone)
    {
        var side = bone.EndsWith("_l", StringComparison.Ordinal) ? SkipLeft : bone.EndsWith("_r", StringComparison.Ordinal) ? SkipRight : 0;
        if (side == 0)
            return 0;

        foreach (var stem in ArmStems)
        {
            if (bone.Contains(stem, StringComparison.Ordinal))
                return (byte)side;
        }

        return 0;
    }

    /// <summary> What the names of the bones of an arm and its hand have in them: upper arm, forearm, their twist and helper bones, the hand, the fingers, what the hand holds. </summary>
    /// <summary> A bone of the head or of what sits on it: long hair and ears hang before a chest and are none of it. </summary>
    private static bool OfHead(string bone)
    {
        foreach (var stem in HeadStems)
        {
            if (bone.StartsWith(stem, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary> A bone of what hangs loose from a body: its tail, and a skirt or the tails of a coat. They lie before the body and are none of it where two bodies meet. </summary>
    private static bool HangsLoose(string bone) => bone.StartsWith("n_sippo", StringComparison.Ordinal) || bone.StartsWith("j_sk_", StringComparison.Ordinal);

    private static readonly string[] HeadStems = ["j_kao", "j_f_", "n_f_", "j_ago", "j_kami", "j_mimi", "j_zer", "j_ex_h", "j_ex_met"];

    private static readonly string[] ArmStems = ["_ude_", "hkata", "_hte_", "hhiji", "hude", "_te_", "_oya_", "_hito_", "_naka_", "_kusu_", "_ko_", "_buki_", "_tekubi"];

    /// <summary> Takes the body's bones as they stand now, to pose from: once a frame, the first time the skin is asked about (<paramref name="stamp"/> tells one frame from the next). </summary>
    public bool Begin(PoseEditor body, long stamp)
    {
        if (frame == stamp && ReferenceEquals(editor, body))
            return ready;

        (frame, editor, ready, doneCount) = (stamp, body, false, 0);
        if (!body.Ready || Skin.Count == 0)
            return false;

        var boneCount = Skin.Bones.Length;
        if (bones.Length != boneCount)
            (bones, boneScale, boneOk) = (new Matrix4x4[boneCount], new float[boneCount], new bool[boneCount]);

        var root = Matrix4x4.CreateScale(body.RootScale) * Matrix4x4.CreateFromQuaternion(body.RootRotation) * Matrix4x4.CreateTranslation(body.RootPosition);
        size = MathF.Max(MathF.Abs(body.RootScale.Y), 1e-3f);
        if (!float.IsFinite(size))
            return false;

        var any = false;
        for (var b = 0; b < boneCount; b++)
        {
            var bone = body.Find(Skin.Bones[b]);
            if (!bone.Valid || !body.TryGet(bone, out var x) || !float.IsFinite(x.Pos.X + x.Pos.Y + x.Pos.Z + x.Rot.X + x.Rot.Y + x.Rot.Z + x.Rot.W + x.Scale.X + x.Scale.Y + x.Scale.Z))
            {
                boneOk[b] = false;
                continue;
            }

            bones[b] = Matrix4x4.CreateScale(x.Scale) * Matrix4x4.CreateFromQuaternion(x.Rot) * Matrix4x4.CreateTranslation(x.Pos) * root;
            boneScale[b] = MathF.Max(MathF.Abs(x.Scale.X), MathF.Max(MathF.Abs(x.Scale.Y), MathF.Abs(x.Scale.Z))) * MathF.Max(MathF.Abs(body.RootScale.X), MathF.Max(size, MathF.Abs(body.RootScale.Z)));
            boneOk[b] = true;
            any = true;
        }

        if (!any)
            return false;

        cell = CellWide * size;
        Array.Fill(head, -1);
        Array.Clear(patchPosed);
        ready = true;
        return true;
    }

    /// <summary> How big the body is against one of usual size: the scale the skin's lengths are worked out at. </summary>
    public float Size => size;

    /// <summary> True when the bones were taken at this look and the skin answers: also after the body itself can no longer be read. </summary>
    public bool Live(long stamp) => ready && frame == stamp;

    /// <summary> Poses the points of every patch of skin that may come within <paramref name="radius"/> of <paramref name="centre"/>, if not already this frame. </summary>
    public void Prepare(Vector3 centre, float radius)
    {
        if (!ready || !float.IsFinite(centre.X + centre.Y + centre.Z + radius))
            return;

        for (var i = 0; i < doneCount; i++)
        {
            var sphere = done[i];
            if (Vector3.Distance(centre, new Vector3(sphere.X, sphere.Y, sphere.Z)) + radius <= sphere.W)
                return;
        }

        var margin = Spread * size;
        for (var k = 0; k < patches.Length; k++)
        {
            if (patchPosed[k])
                continue;

            ref readonly var patch = ref patches[k];
            if (!boneOk[patch.Bone])
                continue;

            var far = radius + patch.Reach * boneScale[patch.Bone] + margin;
            if (Vector3.DistanceSquared(Vector3.Transform(patch.Middle, bones[patch.Bone]), centre) > far * far)
                continue;

            patchPosed[k] = true;
            for (var i = patch.Start; i < patch.End; i++)
                Place(i, armOf[patch.Bone] | (headOf[patch.Bone] ? SkipHead : 0) | (order[i] < Skin.Hair.Length && Skin.Hair[order[i]] ? SkipHair : 0));
        }

        if (doneCount < done.Length)
        {
            done[doneCount++] = new Vector4(centre, radius);
            return;
        }

        // Full: the bigger spheres are the ones worth keeping.
        var smallest = 0;
        for (var i = 1; i < doneCount; i++)
        {
            if (done[i].W < done[smallest].W)
                smallest = i;
        }

        if (radius > done[smallest].W)
            done[smallest] = new Vector4(centre, radius);
    }

    /// <summary> Poses one point, by its place in the order of the patches: neighbours on the body then lie side by side in memory too. </summary>
    private void Place(int i, int arm)
    {
        posed[i].Cell = NoCell;
        var (position, facing, total) = (Vector3.Zero, Vector3.Zero, 0f);
        foreach (ref readonly var carry in carries.AsSpan(carryFrom[i], carryFrom[i + 1] - carryFrom[i]))
        {
            if (!boneOk[carry.Bone])
                continue;

            ref readonly var m = ref bones[carry.Bone];
            position += Vector3.Transform(carry.At, m) * carry.Weight;
            facing += Vector3.TransformNormal(carry.Normal, m) * carry.Weight;
            total += carry.Weight;
        }

        if (!(total > 0.5f))
            return;

        position /= total;
        var length = facing.Length();
        if (!float.IsFinite(position.X + position.Y + position.Z) || !(length > 1e-6f) || !float.IsFinite(length))
            return;

        var (x, y, z) = ((int)MathF.Floor(position.X / cell), (int)MathF.Floor(position.Y / cell), (int)MathF.Floor(position.Z / cell));
        ref var slotOf = ref head[Hash(x, y, z)];
        posed[i] = new Posed { At = position, Next = slotOf, Normal = facing / length, Cell = CellOf(x, y, z) | arm };
        slotOf = i;
    }

    /// <summary> A point that could not be posed is in no cell: its two lowest bits say both arms, which no point is of. </summary>
    private const int NoCell = -1;

    private static int Hash(int x, int y, int z) => (int)((uint)(x * 73856093 ^ y * 19349663 ^ z * 83492791) & (Cells - 1));

    /// <summary> Which cell, in one number above the four bits for the marks: two cells of one body never share it, though they may share a slot. </summary>
    private static int CellOf(int x, int y, int z) => (x & 1023) << 22 | (y & 511) << 13 | (z & 511) << 4;

    /// <summary> Gathers the posed points round a point that count for it, leaving out an arm's skin as asked; how many, and the nearest's distance squared.
    /// The nearest cells are looked in first, and none further off than what is found there leaves room for (<paramref name="more"/>, squared, past the nearest). </summary>
    private int Gather(Vector3 p, float within, float more, int skip, out float nearest)
    {
        nearest = float.MaxValue;
        var count = 0;
        var (cx, cy, cz) = ((int)MathF.Floor(p.X / cell), (int)MathF.Floor(p.Y / cell), (int)MathF.Floor(p.Z / cell));
        var inside = p - new Vector3(cx, cy, cz) * cell;
        var half = 0.5f * cell;
        var limit = within * within;
        var perCell = 1f / (cell * cell);
        foreach (ref readonly var beside in Round[(inside.X > half ? 1 : 0) | (inside.Y > half ? 2 : 0) | (inside.Z > half ? 4 : 0)].AsSpan())
        {
            // They come nearest first: past this one nothing is near enough any more.
            if (beside.Least > limit * perCell)
                break;

            var (ox, oy, oz) = (Off(inside.X, beside.X), Off(inside.Y, beside.Y), Off(inside.Z, beside.Z));
            if (ox * ox + oy * oy + oz * oz > limit)
                continue;

            var (x, y, z) = (cx + beside.X, cy + beside.Y, cz + beside.Z);
            var which = CellOf(x, y, z);
            for (var v = head[Hash(x, y, z)]; v >= 0;)
            {
                ref readonly var point = ref posed[v];
                var here = v;
                v = point.Next;
                if ((point.Cell & ~Marks) != which || (point.Cell & skip) != 0)
                    continue;

                var d2 = Vector3.DistanceSquared(p, point.At);
                if (d2 > limit)
                    continue;

                if (d2 < nearest)
                {
                    nearest = d2;
                    limit = MathF.Min(limit, d2 + more);
                }

                if (count < near.Length)
                {
                    (near[count], nearDistance[count]) = (here, d2);
                    count++;
                    continue;
                }

                var worst = 0;
                for (var i = 1; i < count; i++)
                {
                    if (nearDistance[i] > nearDistance[worst])
                        worst = i;
                }

                if (d2 < nearDistance[worst])
                    (near[worst], nearDistance[worst]) = (here, d2);
            }
        }

        return count;

        float Off(float at, int cells) => cells == 0 ? 0f : cells > 0 ? cells * cell - at : at - (cells + 1) * cell;
    }

    /// <summary> Points further than the nearest by this many kernel widths squared count for less than a hundredth of it: they are left out. </summary>
    private const float Counts = 5f;

    /// <summary> How far a point is from the skin in metres: below zero inside, infinity when no skin is near.
    /// "facing" is the way the skin faces there, zero when none was found. </summary>
    public float Distance(Vector3 p, out Vector3 facing, int skip = 0) => Distance(p, out facing, out _, skip);

    /// <summary> How deep a point lies under the skin in metres: below zero outside, and as deep as the skin is looked for (<see cref="Reach"/>) when none is near.
    /// <see cref="Distance(Vector3, out Vector3, int)"/> goes by the planes of the points nearest by, which is right at the skin. Deep inside, those points mostly face another way
    /// (a crease, the edge of an opening), and a point is as deep as the nearest of them is far. </summary>
    public float Under(Vector3 p, int skip = 0)
    {
        var off = Off(p, skip);
        return float.IsNaN(off) ? Reach * size : -off;
    }

    /// <summary> How far a point is off the skin in metres, measured as <see cref="Under"/> measures: below zero under it; and not a number where no skin is near, which
    /// <see cref="Under"/> cannot tell from deep under it. </summary>
    public float Off(Vector3 p, int skip = 0) => Off(p, out _, skip);

    /// <summary> The same, and the way the skin faces there; nothing where none is near. </summary>
    public float Off(Vector3 p, out Vector3 facing, int skip = 0)
    {
        var under = -Distance(p, out facing, out var nearest, skip);
        if (!float.IsFinite(under))
            return float.NaN;

        // No place on the skin is further from a point of it than the points are apart: so near the skin the planes alone say it.
        var width = MathF.Max(Kernel, Skin.Gap * 1.1f) * size;
        var least = MathF.Sqrt(MathF.Max(nearest * nearest - width * width, 0f));
        return -(under >= 0f ? MathF.Max(under, least) : under + least * (1f - DeformMath.SmoothStep(0f, 0.5f * nearest, -under)));
    }

    /// <summary> The same, and how far the nearest point of the skin is, in metres. </summary>
    private float Distance(Vector3 p, out Vector3 facing, out float away, int skip)
    {
        (facing, away) = (Vector3.Zero, float.PositiveInfinity);
        if (!ready || !float.IsFinite(p.X + p.Y + p.Z))
            return float.PositiveInfinity;

        var within = Reach * size;
        Prepare(p, within);
        var width = MathF.Max(Kernel, Skin.Gap * 1.1f) * size;
        var spread = 1f / (width * width);
        var count = Gather(p, within, Counts * width * width, skip, out var nearest);
        if (count == 0)
            return float.PositiveInfinity;

        away = MathF.Sqrt(nearest);
        var (sum, weights, way) = (0f, 0f, Vector3.Zero);
        for (var i = 0; i < count; i++)
        {
            // Gathered before the nearest was found, and too far to count beside it.
            var further = (nearDistance[i] - nearest) * spread;
            if (further > Counts)
                continue;

            ref readonly var point = ref posed[near[i]];
            var w = MathF.Exp(-further);
            sum += w * Vector3.Dot(p - point.At, point.Normal);
            weights += w;
            way += point.Normal * w;
        }

        if (!(weights > 0f))
            return float.PositiveInfinity;

        var length = way.Length();
        facing = length > 1e-6f ? way / length : Vector3.Zero;
        var distance = sum / weights;
        return float.IsFinite(distance) ? distance : float.PositiveInfinity;
    }

    /// <summary> The nearest place on the skin to a point, and the way the skin faces there.
    /// False when the skin is further than "most". </summary>
    public bool Nearest(Vector3 point, float most, int skip, out Vector3 onSkin, out Vector3 facing)
    {
        (onSkin, facing) = (point, Vector3.Zero);
        if (!ready || !float.IsFinite(point.X + point.Y + point.Z))
            return false;

        Prepare(point, most + Reach * size);
        var p = point;
        for (var pass = 0; pass < 8; pass++)
        {
            var d = Distance(p, out var way, skip);
            if (!float.IsFinite(d) || way == Vector3.Zero)
                return false;

            p -= way * d;
            facing = way;
            if (MathF.Abs(d) < 0.0005f * size)
                break;
        }

        var last = Distance(p, out var there, skip);
        if (!float.IsFinite(last) || MathF.Abs(last) > 0.002f * size || Vector3.Distance(p, point) > most)
            return false;

        (onSkin, facing) = (p, there != Vector3.Zero ? there : facing);
        return true;
    }

    /// <summary> The bone that carries the skin nearest to a point, for <see cref="OnBone"/>; -1 with no skin near. </summary>
    public int BoneBy(Vector3 p, int skip)
    {
        if (!ready || !float.IsFinite(p.X + p.Y + p.Z))
            return -1;

        var within = Reach * size;
        Prepare(p, within);
        var (count, best) = (Gather(p, within, 0f, skip, out _), -1);
        for (var i = 0; i < count; i++)
        {
            if (best < 0 || nearDistance[i] < nearDistance[best])
                best = i;
        }

        return best < 0 ? -1 : main[order[near[best]]];
    }

    /// <summary> A place and two ways in the world as one of the skin's bones has them, in its own space: they stay the same there while something lies still on the body,
    /// however that moves. False without that bone. </summary>
    public bool OnBone(int bone, ref Vector3 at, ref Vector3 one, ref Vector3 two)
    {
        if (!ready || (uint)bone >= (uint)bones.Length || !boneOk[bone] || !Matrix4x4.Invert(bones[bone], out var back))
            return false;

        (at, one, two) = (Vector3.Transform(at, back), Vector3.Normalize(Vector3.TransformNormal(one, back)), Vector3.Normalize(Vector3.TransformNormal(two, back)));
        return float.IsFinite(at.X + at.Y + at.Z + one.X + one.Y + one.Z + two.X + two.Y + two.Z);
    }

    /// <summary> How far the skin stands out before a point inside the body, along a way and no further than <paramref name="most"/>, in metres: the outermost of what is within
    /// <paramref name="wide"/> to either side and <paramref name="high"/> above and below it, and a little beyond for less, so it never jumps as the body moves. What is of the head,
    /// its hair and ears, does not count; nor does what hangs loose from the body, its tail and its skirt, where <paramref name="loose"/> is false. False with none there. </summary>
    public bool StandsOut(Vector3 from, Vector3 way, Vector3 up, float wide, float high, float most, int skip, out float ahead, bool loose = true)
    {
        ahead = 0f;
        var side = Vector3.Cross(up, way);
        if (!ready || !float.IsFinite(from.X + from.Y + from.Z + side.X + side.Y + side.Z + wide + high + most) || side.LengthSquared() < 1e-6f)
            return false;

        side = Vector3.Normalize(side);
        var middle = from + way * (0.5f * most);
        var radius = new Vector3(0.5f * most, wide, high).Length() + BesideLess * size;
        Prepare(middle, radius);

        // The outermost few, the least of them first: one corner of what is worn is not where a chest begins.
        Span<float> outermost = stackalloc float[Outermost];
        outermost.Fill(0f);
        for (var k = 0; k < patches.Length; k++)
        {
            ref readonly var patch = ref patches[k];
            if (!patchPosed[k] || !boneOk[patch.Bone] || headOf[patch.Bone] || (!loose && looseOf[patch.Bone]))
                continue;

            var far = radius + patch.Reach * boneScale[patch.Bone] + Spread * size;
            if (Vector3.DistanceSquared(Vector3.Transform(patch.Middle, bones[patch.Bone]), middle) > far * far)
                continue;

            for (var i = patch.Start; i < patch.End; i++)
            {
                ref readonly var point = ref posed[i];
                if (point.Cell == NoCell || (point.Cell & skip) != 0)
                    continue;

                var off = point.At - from;
                var stands = Vector3.Dot(off, way);
                if (stands <= outermost[0] || stands > most)
                    continue;

                stands -= BesideFall * (MathF.Max(MathF.Abs(Vector3.Dot(off, side)) - wide, 0f) + MathF.Max(MathF.Abs(Vector3.Dot(off, up)) - high, 0f));
                if (stands <= outermost[0])
                    continue;

                var at = 0;
                for (; at + 1 < Outermost && outermost[at + 1] < stands; at++)
                    outermost[at] = outermost[at + 1];
                outermost[at] = stands;
            }
        }

        ahead = outermost[0];
        return ahead > 0f;
    }

    /// <summary> How many points have to stand out as far; and how much less one beyond the sides asked for counts, a metre on, and how far beyond any does, in metres on a body of usual size. </summary>
    private const int Outermost = 4;
    private const float BesideFall = 3f, BesideLess = 0.05f;
}
