using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Dalamud.Bindings.ImGui;
using Entwine.Anims;

namespace Entwine.Windows;

/// <summary> What a preview's people are drawn in: the colour of the user, of everybody else and of what they sit on, and which of them is the user. </summary>
internal readonly record struct FigureLook(Vector4 Me, Vector4 Others, Vector4 Seat, int Mine);

/// <summary> From where people whose joints are handed in are seen: the point looked at, how far from above in radians, where that is in the picture, and how many pixels a metre is there. </summary>
internal readonly record struct FigureCamera(Vector3 Middle, float High, Vector2 At, float Metre);

/// <summary> One moment of a preview as ImGui's own corners, counted from the upper left of its place, so it can be drawn again elsewhere.
/// On a wall full of previews only some move on in each frame. </summary>
internal sealed unsafe class FigureShape
{
    private const int MostCorners = 8;

    private struct Corner
    {
        public Vector2 At;
        public uint Colour;
    }

    private Corner[] corners = new Corner[2048];
    private ushort[] order = new ushort[6144];
    private int cornerCount, orderCount;
    private Vector2 low, high;

    /// <summary> How many corners it takes in a draw list. </summary>
    public int Corners => cornerCount;

    public void Clear()
    {
        (cornerCount, orderCount) = (0, 0);
        (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
    }

    /// <summary> A flat piece that bulges outward, of at most MostCorners corners. Sides with their bit in "soft" fade out over the pixel beyond them,
    /// as most bones are only a few pixels wide. A side that touches the next piece stays hard, so no seam shows. </summary>
    [SkipLocalsInit]
    public void Add(ReadOnlySpan<Vector2> points, int soft, uint colour)
    {
        var count = points.Length;
        var area = 0f;
        var last = points[count - 1];
        foreach (var point in points)
        {
            area += last.X * point.Y - point.X * last.Y;
            last = point;
        }

        // Seen from its edge: nothing to see.
        if (MathF.Abs(area) < 0.02f || count > MostCorners)
            return;
        Room(2 * count, 3 * (count - 2) + 6 * count);
        var first = cornerCount;
        foreach (var point in points)
            Put(point, colour);
        for (var i = 2; i < count; i++)
            Three(first, first + i - 1, first + i);
        if (soft == 0)
            return;

        // The way out of each side, a pixel long; none for a hard one.
        var turn = area > 0f ? 1f : -1f;
        Span<Vector2> ways = stackalloc Vector2[MostCorners];
        for (var i = 0; i < count; i++)
        {
            ways[i] = default;
            if ((soft >> i & 1) == 0)
                continue;
            var side = points[i + 1 == count ? 0 : i + 1] - points[i];
            var length = side.LengthSquared();
            if (length > 1e-8f)
                ways[i] = new Vector2(side.Y, -side.X) * (turn / MathF.Sqrt(length));
        }

        var clear = colour & 0x00FFFFFF;
        Span<int> outer = stackalloc int[MostCorners];
        for (var i = 0; i < count; i++)
        {
            var (before, own) = (ways[i == 0 ? count - 1 : i - 1], ways[i]);
            if (before == default && own == default)
                continue;
            outer[i] = cornerCount;
            Put(points[i] + Between(before, own), clear);
        }

        for (var i = 0; i < count; i++)
        {
            if (ways[i] == default)
                continue;
            var next = i + 1 == count ? 0 : i + 1;
            Three(first + i, first + next, outer[next]);
            Three(first + i, outer[next], outer[i]);
        }
    }

    /// <summary> A ball: its corners on a circle of one are given, and it fades out over the pixel round it. </summary>
    public void Ball(Vector2 middle, float size, ReadOnlySpan<Vector2> round, uint colour)
    {
        var count = round.Length;
        Room(2 * count, 3 * (count - 2) + 6 * count);
        var first = cornerCount;
        foreach (var way in round)
            Put(middle + way * size, colour);
        foreach (var way in round)
            Put(middle + way * (size + 1f), colour & 0x00FFFFFF);
        for (var i = 2; i < count; i++)
            Three(first, first + i - 1, first + i);
        for (var i = 0; i < count; i++)
        {
            var next = i + 1 == count ? 0 : i + 1;
            Three(first + i, first + next, first + count + next);
            Three(first + i, first + count + next, first + count + i);
        }
    }

    /// <summary> A round light on the floor that fades out to its edge. </summary>
    public void Light(Vector2 middle, Vector2 size, uint colour)
    {
        const int around = 24;
        Room(around + 1, 3 * around);
        var first = cornerCount;
        Put(middle, colour);
        for (var i = 0; i < around; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / around);
            Put(middle + new Vector2(cos, sin) * size, colour & 0x00FFFFFF);
        }

        for (var i = 0; i < around; i++)
            Three(first, first + 1 + i, first + 1 + (i + 1) % around);
    }

    /// <summary> Where a corner goes when both its sides move out by theirs; a sharp corner not all the way, or it would be a spike. </summary>
    private static Vector2 Between(Vector2 one, Vector2 two)
    {
        if (one == default || two == default)
            return one + two;
        var middle = (one + two) * 0.5f;
        return middle / MathF.Max(middle.LengthSquared(), 0.25f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Put(Vector2 at, uint colour)
    {
        (low, high) = (Vector2.Min(low, at), Vector2.Max(high, at));
        ref var corner = ref corners[cornerCount++];
        (corner.At, corner.Colour) = (at, colour);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Three(int a, int b, int c)
    {
        var to = order.AsSpan(orderCount, 3);
        (to[0], to[1], to[2]) = ((ushort)a, (ushort)b, (ushort)c);
        orderCount += 3;
    }

    private void Room(int more, int moreOrder)
    {
        if (cornerCount + more > corners.Length)
            Array.Resize(ref corners, 2 * corners.Length);
        if (orderCount + moreOrder > order.Length)
            Array.Resize(ref order, 2 * order.Length);
    }

    /// <summary> Shows it with its upper left at a place, and nothing of it outside the room it was made for. Where a list is full the renderer goes on in a new part of it; one that can not leaves it out. </summary>
    public void Draw(ImDrawListPtr list, Vector2 at, Vector2 room)
    {
        const int most = ushort.MaxValue;
        if (cornerCount == 0 || cornerCount >= most || (list.Flags & ImDrawListFlags.AllowVtxOffset) == 0 && list.VtxCurrentIdx + cornerCount >= most)
            return;

        var over = low.X < 0f || low.Y < 0f || high.X > room.X || high.Y > room.Y;
        if (over)
            list.PushClipRect(at, at + room, true);
        // The plain white these are coloured on is in the texture of the font in use, as for ImGui's own shapes.
        list.PushTextureID(ImGui.GetFontTexIdWhitePixel());
        list.PrimReserve(orderCount, cornerCount);
        var plain = ImGui.GetFontTexUvWhitePixel();
        var into = list.VtxWritePtr.Handle;
        var numbers = list.IdxWritePtr;
        var first = list.VtxCurrentIdx;
        fixed (Corner* from = corners)
        fixed (ushort* own = order)
        {
            for (var i = 0; i < cornerCount; i++)
            {
                into[i].Pos = from[i].At + at;
                into[i].Uv = plain;
                into[i].Col = from[i].Colour;
            }

            var done = 0;
            for (var add = new Vector<ushort>((ushort)first); done <= orderCount - Vector<ushort>.Count; done += Vector<ushort>.Count)
                Unsafe.WriteUnaligned(numbers + done, Unsafe.ReadUnaligned<Vector<ushort>>(own + done) + add);
            for (; done < orderCount; done++)
                numbers[done] = (ushort)(own[done] + first);
        }

        list.VtxWritePtr = new ImDrawVertPtr(into + cornerCount);
        list.IdxWritePtr = numbers + orderCount;
        list.VtxCurrentIdx = first + (uint)cornerCount;
        list.PopTextureID();
        if (over)
            list.PopClipRect();
    }
}

/// <summary> Draws the people of a preview as solid eight-sided bones, lit from one side, with a shadow on the floor and the bench they sit on.
/// One at a time, on the thread that draws. X is to the viewer's right, Y up, and Z away from them. </summary>
internal static class Figures
{
    private struct Side
    {
        public Vector2 A, B, C, D;
        public uint Colour;

        /// <summary> Three or four corners, or 0 for a ball round A. </summary>
        public byte Count;
        public byte Soft;
        public float Ball;
    }

    /// <summary> How thick each bone is, in the order of <see cref="PreviewClip.Lines"/>. </summary>
    private static readonly float[] Thick =
    [
        0.036f, 0.041f, 0.036f, 0.022f, 0.079f,
        0.022f, 0.031f, 0.026f, 0.022f, 0.022f, 0.031f, 0.026f, 0.022f,
        0.024f, 0.043f, 0.035f, 0.024f, 0.024f, 0.043f, 0.035f, 0.024f,
    ];

    private static readonly float[] Balls = MakeBalls();

    /// <summary> The corners of a ball of so many, on a circle of one. </summary>
    private const int FewestCorners = 5, MostCorners = 14;
    private static readonly Vector2[][] Rounds = MakeRounds();

    /// <summary> Where the light comes from, how much of a full shadow's length is shown, for most sit or lie on something that is not drawn and under them it looks right, and how dark it is. </summary>
    private static readonly Vector3 Sun = Vector3.Normalize(new Vector3(0.55f, 1.35f, 0.8f));
    private const float Slant = 0.08f, Shade = 0.32f;

    private static Side[] sides = new Side[512];
    private static float[] depths = new float[512];
    private static int[] places = new int[512];
    private static int count;

    /// <summary> From where a preview is seen: its own axes in the world, and in turn the world's up, its X and the light as it sees them. </summary>
    private readonly ref struct Eye
    {
        private readonly Vector3 at, right, up, forward, fall;
        private readonly Vector2 middle;
        private readonly uint strength;
        public readonly float Focal;
        public readonly Vector3 Up, Across, Light;

        public Eye(PairView view, Vector2 middle, float focal)
            : this(view.Middle, view.Round, view.High, middle, focal)
        {
        }

        public Eye(Vector3 looksAt, float round, float high, Vector2 middle, float focal)
        {
            (var back, right, up) = PairView.Eye(round, high);
            (at, forward, this.middle, Focal) = (looksAt + back * PairView.Far, -back, middle, focal);
            strength = (uint)(Math.Clamp(ImGui.GetStyle().Alpha, 0f, 1f) * 255f + 0.5f);
            (Up, Across, Light) = (Way(Vector3.UnitY), Way(Vector3.UnitX), Way(Sun));
            fall = Way(new Vector3(Slant * Sun.X / Sun.Y, 1f, Slant * Sun.Z / Sun.Y));
        }

        public Vector3 Way(Vector3 world) => new(Vector3.Dot(world, right), Vector3.Dot(world, up), Vector3.Dot(world, forward));

        public Vector3 See(Vector3 world) => Way(world - at);

        public Vector2 Show(Vector3 seen) => middle + new Vector2(seen.X, -seen.Y) * (Focal / MathF.Max(seen.Z, 0.1f));

        /// <summary> Where the shadow of a place falls on the floor. </summary>
        public Vector3 Shadow(Vector3 seen) => seen - fall * (Vector3.Dot(seen, Up) + at.Y);

        public uint Pack(Vector3 colour, float solid = 1f)
        {
            colour = Vector3.Min(colour, Vector3.One) * 255f + new Vector3(0.5f);
            return (uint)colour.X | (uint)colour.Y << 8 | (uint)colour.Z << 16 | (uint)(strength * solid) << 24;
        }

        /// <summary> A side turned this way in the light. </summary>
        public uint Lit(Vector3 colour, Vector3 facing) => Pack(colour * (0.50f + 0.16f * Vector3.Dot(facing, Up) + 0.50f * MathF.Max(Vector3.Dot(facing, Light), 0f)));
    }

    /// <summary> The ball at a joint is as thick as the thickest bone that ends there, up to a size. </summary>
    private static float[] MakeBalls()
    {
        var balls = new float[PreviewClip.Joints];
        for (var i = 0; i < Thick.Length; i++)
        {
            var (from, to) = PreviewClip.Lines[i];
            balls[(int)from] = MathF.Max(balls[(int)from], MathF.Min(Thick[i], 0.036f));
            balls[(int)to] = MathF.Max(balls[(int)to], MathF.Min(Thick[i], 0.036f));
        }

        return balls;
    }

    private static Vector2[][] MakeRounds()
    {
        var rounds = new Vector2[MostCorners + 1][];
        for (var corners = FewestCorners; corners <= MostCorners; corners++)
        {
            rounds[corners] = new Vector2[corners];
            for (var k = 0; k < corners; k++)
                rounds[corners][k] = new Vector2(MathF.Cos(MathF.Tau * k / corners), MathF.Sin(MathF.Tau * k / corners));
        }

        return rounds;
    }

    /// <summary> Works out how a preview looks at a moment, as large as its place lets it be, with everybody where they are in <paramref name="view"/>. </summary>
    public static void Make(FigureShape into, PairView view, float time, Vector2 room, float scale, in FigureLook look)
    {
        into.Clear();
        var free = room - new Vector2(14f, 10f) * scale;
        var each = MathF.Min(MathF.Min(free.X / view.BoxSize.X, free.Y / view.BoxSize.Y), free.Y / 1.35f);
        if (!(each > 0f) || !float.IsFinite(each))
            return;

        var eye = new Eye(view, room * 0.5f - new Vector2(view.BoxMiddle.X, -view.BoxMiddle.Y) * each, each * PairView.Far);
        count = 0;
        if (view.Seat is { } seat)
            Bench(into, eye, seat.From, seat.To, Rgb(look.Seat));
        if (view.Bed is { } bed)
            Bed(into, eye, bed, Rgb(look.Seat));
        Span<Vector3> joints = stackalloc Vector3[PreviewClip.Joints];
        for (var person = 0; person < view.People; person++)
        {
            view.At(person, time, joints);
            Body(into, eye, joints, Vector3.Lerp(Rgb(person == look.Mine ? look.Me : look.Others), Vector3.One, 0.10f));
        }

        Paint(into);
    }

    /// <summary> The same with joints that are handed in, those of the first person first and then the next one's, and a colour for each: dimmed by the caller for who is not all there.
    /// Each stands in a little light, as strong as "lights" says, of their own colour or the one in "floors". The joints are used up by this. </summary>
    public static void Make(FigureShape into, Span<Vector3> joints, ReadOnlySpan<Vector4> colours, ReadOnlySpan<float> lights, in FigureCamera camera, ReadOnlySpan<Vector4> floors = default)
    {
        into.Clear();
        var eye = new Eye(camera.Middle, 0f, camera.High, camera.At, camera.Metre * PairView.Far);
        count = 0;
        for (var person = 0; person < colours.Length; person++)
        {
            var own = joints.Slice(person * PreviewClip.Joints, PreviewClip.Joints);
            var floor = (own[(int)FigureJoint.FootL] + own[(int)FigureJoint.FootR]) * 0.5f;
            var wide = 0.42f * camera.Metre;
            into.Light(eye.Show(eye.See(floor with { Y = 0f })), new Vector2(wide, wide * 0.24f), eye.Pack(Rgb(floors.IsEmpty ? colours[person] : floors[person]), lights[person]));
        }

        for (var person = 0; person < colours.Length; person++)
            Body(into, eye, joints.Slice(person * PreviewClip.Joints, PreviewClip.Joints), Vector3.Lerp(Rgb(colours[person]), Vector3.One, 0.10f));
        Paint(into);
    }

    /// <summary> Where a place in the world is in such a picture. </summary>
    public static Vector2 Place(in FigureCamera camera, Vector3 world)
    {
        var eye = new Eye(camera.Middle, 0f, camera.High, camera.At, camera.Metre * PairView.Far);
        return eye.Show(eye.See(world));
    }

    /// <summary> Puts down all that was gathered, from the back to the front, so what is nearer covers what is behind it. </summary>
    private static void Paint(FigureShape into)
    {
        Array.Sort(depths, places, 0, count);
        Span<Vector2> points = stackalloc Vector2[4];
        for (var i = count - 1; i >= 0; i--)
        {
            ref var side = ref sides[places[i]];
            var corners = (int)side.Count;
            if (corners == 0)
            {
                into.Ball(side.A, side.Ball, Rounds[Math.Clamp((int)(4f + side.Ball * 1.2f), FewestCorners, MostCorners)], side.Colour);
                continue;
            }

            (points[0], points[1], points[2], points[3]) = (side.A, side.B, side.C, side.D);
            into.Add(points[..corners], side.Soft, side.Colour);
        }
    }

    private static Vector3 Rgb(Vector4 colour) => new(colour.X, colour.Y, colour.Z);

    /// <summary> Room for one more side, this far away. </summary>
    private static ref Side Next(float depth)
    {
        if (count == sides.Length)
        {
            Array.Resize(ref sides, 2 * count);
            Array.Resize(ref depths, 2 * count);
            Array.Resize(ref places, 2 * count);
        }

        (depths[count], places[count]) = (depth, count);
        return ref sides[count++];
    }

    // ---- somebody ----

    private static void Body(FigureShape into, in Eye eye, Span<Vector3> joints, Vector3 colour)
    {
        Span<Vector2> shown = stackalloc Vector2[PreviewClip.Joints];
        var ball = eye.Pack(colour * 0.86f);
        for (var j = 0; j < joints.Length; j++)
        {
            var at = joints[j] = eye.See(joints[j]);
            shown[j] = eye.Show(at);
            Next(at.Z - Balls[j] * 0.4f) = new Side { A = shown[j], Colour = ball, Ball = Balls[j] * 0.46f * eye.Focal / MathF.Max(at.Z, 0.1f) };
        }

        for (var i = 0; i < Thick.Length; i++)
        {
            var (from, to) = PreviewClip.Lines[i];
            // The arms and legs hang, the trunk and the head stand: a bone turns round itself only where it points the other way.
            Bone(into, eye, joints[(int)from], joints[(int)to], shown[(int)from], shown[(int)to], colour, Thick[i], to == FigureJoint.Crown ? 0.45f : 0.2f, to <= FigureJoint.Crown ? 1f : -1f);
        }
    }

    /// <summary> A bone from one joint to the next: four sides that open quickly from its root to its waist, and four that close slowly to its tip. </summary>
    [SkipLocalsInit]
    private static void Bone(FigureShape into, in Eye eye, Vector3 root, Vector3 tip, Vector2 rootShown, Vector2 tipShown, Vector3 colour, float wide, float waistAt, float rest)
    {
        var line = tip - root;
        var length = line.Length();
        if (!(length >= 0.004f))
            return;

        // Its own axes, carried along from how it rests: they never jump while it swings.
        var way = line / length;
        var one = eye.Across;
        var turned = 1f + rest * Vector3.Dot(way, eye.Up);
        if (turned > 0.001f)
            one -= Vector3.Dot(way, one) / turned * (way + eye.Up * rest);
        var two = Vector3.Cross(way, one);
        var waist = root + line * waistAt;
        ReadOnlySpan<Vector3> round = [waist + one * wide, waist + two * wide, waist - one * wide, waist - two * wide];
        ReadOnlySpan<Vector2> roundShown = [eye.Show(round[0]), eye.Show(round[1]), eye.Show(round[2]), eye.Show(round[3])];

        // Where each side is turned, first those to the tip, and a bit for each that is turned to the eye.
        Span<Vector3> facing = stackalloc Vector3[8];
        var there = 0;
        for (var half = 0; half < 8; half += 4)
        {
            var (end, far, along) = half == 0 ? (tip, length * (1f - waistAt), wide) : (root, length * waistAt, -wide);
            var size = 1f / MathF.Sqrt(2f * far * far + wide * wide);
            var (a, b, c) = (one * (far * size), two * (far * size), way * (along * size));
            (facing[half], facing[half + 1], facing[half + 2], facing[half + 3]) = (c + a + b, c + b - a, c - a - b, c + a - b);
            for (var k = half; k < half + 4; k++)
                if (Vector3.Dot(facing[k], end) < 0f)
                    there |= 1 << k;
        }

        for (var k = 0; k < 8; k++)
        {
            if ((there >> k & 1) == 0)
                continue;

            // Only where the bone ends to the eye does a side fade out: at the waist by the one across it, towards the end by its neighbours.
            var (own, half) = (k & 3, k & 4);
            var (next, before) = ((own + 1) & 3, (own + 3) & 3);
            var soft = (~there >> (own + 4 - half) & 1) | (~there >> (next + half) & 1) << 1 | (~there >> (before + half) & 1) << 2;
            ref var side = ref Next((round[own].Z + round[next].Z + (half == 0 ? tip.Z : root.Z)) / 3f);
            (side.A, side.B, side.C, side.Count, side.Soft) = (roundShown[own], roundShown[next], half == 0 ? tipShown : rootShown, 3, (byte)soft);
            side.Colour = eye.Lit(colour, facing[k]);
        }

        var (shadeRoot, shadeTip) = (eye.Shadow(root), eye.Shadow(tip));
        var aside = Vector3.Cross(shadeTip - shadeRoot, eye.Up);
        var broad = aside.Length();
        if (broad < 1e-4f)
            return;
        aside *= wide / broad;
        var shadeWaist = Vector3.Lerp(shadeRoot, shadeTip, waistAt);
        into.Add([eye.Show(shadeRoot), eye.Show(shadeWaist + aside), eye.Show(shadeTip), eye.Show(shadeWaist - aside)], -1, eye.Pack(Vector3.Zero, Shade));
    }

    // ---- what they sit on ----

    /// <summary> A board on four legs. </summary>
    private static void Bench(FigureShape into, in Eye eye, Vector3 low, Vector3 high, Vector3 colour)
    {
        const float leg = 0.05f, inside = 0.05f;
        ReadOnlySpan<Vector3> corners = [low, low with { X = high.X }, high with { Y = low.Y }, low with { Z = high.Z }];
        Span<Vector2> shade = stackalloc Vector2[4];
        for (var i = 0; i < 4; i++)
        {
            shade[i] = eye.Show(eye.Shadow(eye.See(corners[i])));
            var at = new Vector3((i & 1) == 0 ? low.X + inside : high.X - inside - leg, 0f, (i & 2) == 0 ? low.Z + inside : high.Z - inside - leg);
            Box(eye, at, new Vector3(at.X + leg, low.Y, at.Z + leg), colour);
        }

        into.Add(shade, -1, eye.Pack(Vector3.Zero, Shade));
        Box(eye, low, high, colour);
    }

    /// <summary> A mattress with a pillow, and a board behind that. Everybody is on it, so it is drawn before them and their shadows; only the board can be in front of somebody. </summary>
    private static void Bed(FigureShape into, in Eye eye, in AnimBed bed, Vector3 colour)
    {
        Slab(into, eye, bed.From, bed.To, colour);
        Slab(into, eye, bed.Pillow.From, bed.Pillow.To, Vector3.Lerp(colour, Vector3.One, 0.32f));
        Box(eye, bed.Board.From, bed.Board.To, colour * 0.8f);
    }

    /// <summary> A block that nothing is behind of. </summary>
    private static void Slab(FigureShape into, in Eye eye, Vector3 from, Vector3 to, Vector3 colour)
    {
        Span<Vector2> points = stackalloc Vector2[4];
        for (var face = 0; face < 6; face++)
        {
            var (axis, end) = (face / 2, face % 2);
            var (one, two) = ((axis + 1) % 3, (axis + 2) % 3);
            var (facing, corner) = (Vector3.Zero, end == 0 ? from : to);
            facing[axis] = end * 2f - 1f;
            var turned = eye.Way(facing);
            if (Vector3.Dot(turned, eye.See(corner)) >= 0f)
                continue;

            for (var i = 0; i < 4; i++)
            {
                (corner[one], corner[two]) = (i is 1 or 2 ? to[one] : from[one], i >= 2 ? to[two] : from[two]);
                points[i] = eye.Show(eye.See(corner));
            }

            into.Add(points, 15, eye.Lit(colour, turned));
        }
    }

    /// <summary> In pieces small enough to be sorted among the bones by how far away they are. </summary>
    private static void Box(in Eye eye, Vector3 from, Vector3 to, Vector3 colour)
    {
        const float piece = 0.16f;
        var size = to - from;
        for (var face = 0; face < 6; face++)
        {
            var (axis, end) = (face / 2, face % 2);
            var (facing, corner) = (Vector3.Zero, from);
            facing[axis] = end * 2f - 1f;
            corner[axis] += end * size[axis];
            var (turned, start) = (eye.Way(facing), eye.See(corner));
            if (Vector3.Dot(turned, start) >= 0f)
                continue;

            var (one, two) = ((axis + 1) % 3, (axis + 2) % 3);
            var (along, across) = (Math.Max(1, (int)MathF.Ceiling(size[one] / piece)), Math.Max(1, (int)MathF.Ceiling(size[two] / piece)));
            var (step, step2) = (Vector3.Zero, Vector3.Zero);
            (step[one], step2[two]) = (size[one] / along, size[two] / across);
            (step, step2) = (eye.Way(step), eye.Way(step2));
            var ink = eye.Lit(colour, turned);
            for (var i = 0; i < along; i++)
                for (var k = 0; k < across; k++)
                {
                    // A little further than it is: whoever sits on it is in front of it.
                    var a = start + step * i + step2 * k;
                    ref var side = ref Next(a.Z + (step.Z + step2.Z) * 0.5f + 0.10f);
                    (side.A, side.B, side.C, side.D) = (eye.Show(a), eye.Show(a + step), eye.Show(a + step + step2), eye.Show(a + step2));
                    var soft = (k == 0 ? 1 : 0) | (i == along - 1 ? 2 : 0) | (k == across - 1 ? 4 : 0) | (i == 0 ? 8 : 0);
                    (side.Colour, side.Count, side.Soft) = (ink, 4, (byte)soft);
                }
        }
    }
}
