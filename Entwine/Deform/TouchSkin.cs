using System;
using System.Numerics;
using Entwine.Fluid;

namespace Entwine.Deform;

/// <summary>
/// The real skin of one body, for hands: the whole skin its models show (<see cref="FluidSkin"/>, read for cum too, clothes and hair included), posed
/// only where a hand is, with a smooth surface laid over its points: each point's own little plane, the nearer ones counting the more. What a palm rests
/// on, what fingers close onto and what an arm keeps out of, in place of the shapes guessed from the places.
/// </summary>
/// <remarks>
/// The points' data at rest is the cum skin's own and is only read here; what is posed each frame is kept apart, so cum and hands never pose for each
/// other. Distances are in the world, in metres.
/// </remarks>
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

    public readonly FluidSkin Skin;

    // At rest, worked out once: the bone that carries each point the most, the points of each bone (order[start[b] .. start[b + 1]]), how far a bone's
    // points lie from it, and which bones are of an arm.
    private readonly ushort[] main;
    private readonly int[] start, order;
    private readonly float[] reach;
    private readonly byte[] armOf;

    // This frame.
    private long frame = long.MinValue;
    private PoseEditor? editor;
    private Matrix4x4[] bones = [];
    private Vector3[] boneAt = [];
    private float[] boneScale = [];
    private bool[] boneOk = [], bonePosed = [];
    private readonly Vector3[] at, normal;
    private float size = 1f;
    private bool ready;

    // The points posed this frame, by where they are.
    private const int Cells = 4096;
    private readonly int[] head = new int[Cells];
    private readonly int[] next;
    private float cell = 0.04f;

    // Spheres already posed this frame, so that the same question again costs nothing.
    private readonly Vector4[] done = new Vector4[8];
    private int doneCount;

    // Scratch for one question: the points near it and how far they are, and which points it has seen (a point is in one slot, but several cells share a slot).
    private readonly int[] near = new int[512];
    private readonly float[] nearDistance = new float[512];
    private readonly int[] seenIn;
    private int question;

    public TouchSkin(FluidSkin skin)
    {
        Skin = skin;
        var count = skin.Count;
        var boneCount = skin.Bones.Length;
        main = new ushort[count];
        at = new Vector3[count];
        normal = new Vector3[count];
        next = new int[count];
        seenIn = new int[count];
        reach = new float[boneCount];
        armOf = new byte[boneCount];
        var counts = new int[boneCount + 1];
        for (var v = 0; v < count; v++)
        {
            var (best, weight) = (0, -1f);
            for (var k = 0; k < FluidSkin.Influences; k++)
            {
                var slot = v * FluidSkin.Influences + k;
                if (skin.Weight[slot] > weight)
                    (best, weight) = (k, skin.Weight[slot]);
            }

            var slotBest = v * FluidSkin.Influences + best;
            var bone = skin.BoneOf[slotBest];
            main[v] = bone;
            counts[bone + 1]++;
            var far = skin.Local[slotBest].Length();
            if (float.IsFinite(far) && far > reach[bone])
                reach[bone] = far;
        }

        start = new int[boneCount + 1];
        for (var b = 0; b < boneCount; b++)
            start[b + 1] = start[b] + counts[b + 1];
        order = new int[count];
        var fill = new int[boneCount];
        for (var v = 0; v < count; v++)
        {
            var bone = main[v];
            order[start[bone] + fill[bone]++] = v;
        }

        for (var b = 0; b < boneCount; b++)
            armOf[b] = ArmSide(skin.Bones[b]);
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
            (bones, boneAt, boneScale, boneOk, bonePosed) = (new Matrix4x4[boneCount], new Vector3[boneCount], new float[boneCount], new bool[boneCount], new bool[boneCount]);

        var root = Matrix4x4.CreateScale(body.RootScale) * Matrix4x4.CreateFromQuaternion(body.RootRotation) * Matrix4x4.CreateTranslation(body.RootPosition);
        size = MathF.Max(MathF.Abs(body.RootScale.Y), 1e-3f);
        if (!float.IsFinite(size))
            return false;

        var any = false;
        for (var b = 0; b < boneCount; b++)
        {
            bonePosed[b] = false;
            var bone = body.Find(Skin.Bones[b]);
            if (!bone.Valid || !body.TryGet(bone, out var x) || !float.IsFinite(x.Pos.X + x.Pos.Y + x.Pos.Z + x.Rot.X + x.Rot.Y + x.Rot.Z + x.Rot.W + x.Scale.X + x.Scale.Y + x.Scale.Z))
            {
                boneOk[b] = false;
                continue;
            }

            bones[b] = Matrix4x4.CreateScale(x.Scale) * Matrix4x4.CreateFromQuaternion(x.Rot) * Matrix4x4.CreateTranslation(x.Pos) * root;
            boneAt[b] = bones[b].Translation;
            boneScale[b] = MathF.Max(MathF.Abs(x.Scale.X), MathF.Max(MathF.Abs(x.Scale.Y), MathF.Abs(x.Scale.Z))) * MathF.Max(MathF.Abs(body.RootScale.X), MathF.Max(size, MathF.Abs(body.RootScale.Z)));
            boneOk[b] = true;
            any = true;
        }

        if (!any)
            return false;

        cell = 0.04f * size;
        Array.Fill(head, -1);
        ready = true;
        return true;
    }

    /// <summary> How big the body is against one of usual size: the scale the skin's lengths are worked out at. </summary>
    public float Size => size;

    /// <summary> Poses the points of every bone whose skin may come within <paramref name="radius"/> of <paramref name="centre"/>, if not already this frame. </summary>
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
        for (var b = 0; b < bonePosed.Length; b++)
        {
            if (bonePosed[b] || !boneOk[b] || start[b] == start[b + 1])
                continue;

            var far = radius + reach[b] * boneScale[b] + margin;
            if (Vector3.DistanceSquared(boneAt[b], centre) > far * far)
                continue;

            bonePosed[b] = true;
            for (var i = start[b]; i < start[b + 1]; i++)
                Place(order[i]);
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

    private void Place(int v)
    {
        var position = Vector3.Zero;
        var facing = Vector3.Zero;
        var total = 0f;
        for (var k = 0; k < FluidSkin.Influences; k++)
        {
            var slot = v * FluidSkin.Influences + k;
            var w = Skin.Weight[slot];
            int bone = Skin.BoneOf[slot];
            if (!(w > 0f) || bone >= boneOk.Length || !boneOk[bone])
                continue;

            ref readonly var m = ref bones[bone];
            position += Vector3.Transform(Skin.Local[slot], m) * w;
            facing += Vector3.TransformNormal(Skin.LocalNormal[slot], m) * w;
            total += w;
        }

        if (!(total > 0.5f))
            return;

        position /= total;
        var length = facing.Length();
        if (!float.IsFinite(position.X + position.Y + position.Z) || !(length > 1e-6f) || !float.IsFinite(length))
            return;

        at[v] = position;
        normal[v] = facing / length;
        var slotOf = Slot(position);
        next[v] = head[slotOf];
        head[slotOf] = v;
    }

    private int Slot(Vector3 p) => Hash((int)MathF.Floor(p.X / cell), (int)MathF.Floor(p.Y / cell), (int)MathF.Floor(p.Z / cell));

    private static int Hash(int x, int y, int z) => (int)((uint)(x * 73856093 ^ y * 19349663 ^ z * 83492791) & (Cells - 1));

    /// <summary> Gathers the posed points within <paramref name="within"/> of a point, leaving out an arm's skin as asked; how many, and the nearest's distance squared. </summary>
    private int Gather(Vector3 p, float within, int skip, out float nearest, int span = 0)
    {
        nearest = float.MaxValue;
        var count = 0;
        if (++question == int.MaxValue)
        {
            Array.Clear(seenIn);
            question = 1;
        }

        if (span <= 0)
            span = Math.Clamp((int)MathF.Ceiling(within / cell), 1, 3);
        var (cx, cy, cz) = ((int)MathF.Floor(p.X / cell), (int)MathF.Floor(p.Y / cell), (int)MathF.Floor(p.Z / cell));
        var limit = within * within;
        for (var dx = -span; dx <= span; dx++)
        for (var dy = -span; dy <= span; dy++)
        for (var dz = -span; dz <= span; dz++)
        {
            for (var v = head[Hash(cx + dx, cy + dy, cz + dz)]; v >= 0; v = next[v])
            {
                if (skip != 0 && (armOf[main[v]] & skip) != 0)
                    continue;

                if (seenIn[v] == question)
                    continue;
                seenIn[v] = question;

                var d2 = Vector3.DistanceSquared(p, at[v]);
                if (d2 > limit)
                    continue;

                if (count < near.Length)
                {
                    (near[count], nearDistance[count]) = (v, d2);
                    count++;
                }
                else
                {
                    var worst = 0;
                    for (var i = 1; i < count; i++)
                    {
                        if (nearDistance[i] > nearDistance[worst])
                            worst = i;
                    }

                    if (d2 < nearDistance[worst])
                        (near[worst], nearDistance[worst]) = (v, d2);
                }

                nearest = MathF.Min(nearest, d2);
            }
        }

        return count;
    }

    /// <summary>
    /// How far a point (in the world) is outside the skin, in metres; below zero inside. Further than <see cref="Reach"/> from any skin it is taken
    /// for outside: <see cref="float.PositiveInfinity"/>. <paramref name="facing"/> is the way the skin faces there, zero where none was found.
    /// </summary>
    public float Distance(Vector3 p, out Vector3 facing, int skip = 0)
    {
        facing = Vector3.Zero;
        if (!ready || !float.IsFinite(p.X + p.Y + p.Z))
            return float.PositiveInfinity;

        var within = Reach * size;
        Prepare(p, within);
        var width = MathF.Max(Kernel, Skin.Gap * 1.1f) * size;
        var spread = 1f / (width * width);

        // The cells right round the point first: they hold every point within a cell of it. Where the nearest is so near that nothing further than a
        // cell could count for more than a fiftieth of it, that is all there is to it (a hand on the skin: most of what is asked). Else the whole reach.
        var count = Gather(p, within, skip, out var nearest, span: 1);
        if (count == 0 || nearest + 4f * width * width > cell * cell)
            count = Gather(p, within, skip, out nearest);
        if (count == 0)
            return float.PositiveInfinity;

        var (sum, weights, way) = (0f, 0f, Vector3.Zero);
        for (var i = 0; i < count; i++)
        {
            var v = near[i];
            var w = MathF.Exp(-(nearDistance[i] - nearest) * spread);
            sum += w * Vector3.Dot(p - at[v], normal[v]);
            weights += w;
            way += normal[v] * w;
        }

        if (!(weights > 0f))
            return float.PositiveInfinity;

        var length = way.Length();
        facing = length > 1e-6f ? way / length : Vector3.Zero;
        var distance = sum / weights;
        return float.IsFinite(distance) ? distance : float.PositiveInfinity;
    }

    /// <summary>
    /// The nearest place on the skin to a point (in the world), found by going along the skin's facing as far as the point is out of it, a few times; with
    /// the way the skin faces there. False where no skin is near enough, or the nearest is further than <paramref name="most"/>.
    /// </summary>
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

    /// <summary>
    /// Where the skin is along a line through <paramref name="point"/> that goes the way <paramref name="way"/> points (unit length): the nearest place
    /// on that line where the skin is, looked for in from the point down to <paramref name="below"/> metres where the point is outside, out from it up
    /// to <paramref name="above"/> metres where it is inside. How far out from the point that is (below zero: in from it), and the way the skin faces
    /// there. False where no skin is found within that.
    /// </summary>
    public bool Onto(Vector3 point, Vector3 way, float above, float below, int skip, out float lift, out Vector3 facing)
    {
        (lift, facing) = (0f, Vector3.Zero);
        if (!ready || !float.IsFinite(point.X + point.Y + point.Z + way.X + way.Y + way.Z + above + below) || !(above >= 0f) || !(below >= 0f))
            return false;

        Prepare(point + way * ((above - below) * 0.5f), (above + below) * 0.5f + Reach * size);
        var least = 0.002f * size;
        var most = 0.015f * size;
        var here = Distance(point, out _, skip);
        var inside = here < 0f;
        var (t, was) = (0f, here);
        var end = inside ? above : -below;
        for (var steps = 0; steps < 96; steps++)
        {
            if (inside ? t >= end : t <= end)
                break;

            var step = float.IsFinite(was) ? Math.Clamp(MathF.Abs(was) * 0.8f, least, most) : most;
            var then = inside ? MathF.Min(t + step, end) : MathF.Max(t - step, end);
            var now = Distance(point + way * then, out _, skip);
            if (inside ? now >= 0f : now < 0f)
            {
                // The skin is between t and then: halve the way a few times.
                var (from, to) = (t, then);
                for (var i = 0; i < 6; i++)
                {
                    var middle = 0.5f * (from + to);
                    var d = Distance(point + way * middle, out _, skip);
                    if (inside ? d < 0f : d >= 0f)
                        from = middle;
                    else
                        to = middle;
                }

                lift = 0.5f * (from + to);
                Distance(point + way * lift, out facing, skip);
                return facing != Vector3.Zero;
            }

            (t, was) = (then, now);
        }

        if (!inside)
            return false;

        // Still inside as far out as it may go: something big stands out there. As far out as allowed.
        lift = above;
        Distance(point + way * lift, out facing, skip);
        return facing != Vector3.Zero;
    }
}
