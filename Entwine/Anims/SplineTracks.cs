using System;
using System.Buffers.Binary;
using System.IO;
using System.Numerics;
using Entwine.Cum;

namespace Entwine.Anims;

/// <summary> hkaSplineCompressedAnimation: the clip is cut into blocks of up to 256 frames, and in each block every track's place, turn and size is left out, one value,
/// or a curve (a B-spline of degree 1 to 3, with its knots counted in frames) through points squeezed into a few bits.
/// <para> A block begins with four bytes per track (how its numbers are squeezed, then what there is of its place, turn and size) and one per float track;
/// then the tracks follow one after another. Where a track begins is only known by going past all before it, so that is done once per block and kept. </para> </summary>
internal sealed class SplineTracks : IClipTracks
{
    private const int MostDegree = 3;

    /// <summary> How a turn is squeezed. </summary>
    private const int Polar32 = 0, ThreeComp40 = 1, ThreeComp48 = 2, ThreeComp24 = 3, Straight16 = 4, Whole = 5;

    private readonly ReadOnlyMemory<byte> data;
    private readonly int blocks, framesPerBlock, maskSize;
    private readonly float frameSeconds;
    private readonly int[] blockAt;

    /// <summary> Per block, once it is asked for: where the place, turn and size of each track begin in the data. </summary>
    private readonly int[]?[] places;

    public int Tracks { get; }
    public int Frames { get; }
    public float Duration { get; }

    public SplineTracks(Clip clip)
    {
        var animation = clip.Animation;
        Tracks = clip.Tracks;
        Duration = clip.Duration;
        Frames = ClipFile.Int(animation, "numFrames");
        blocks = ClipFile.Int(animation, "numBlocks");
        framesPerBlock = ClipFile.Int(animation, "maxFramesPerBlock");
        maskSize = ClipFile.Int(animation, "maskAndQuantizationSize");
        frameSeconds = ClipFile.Real(animation, "frameDuration");
        data = animation.Get("data") is not HkArray array ? default : !array.Raw.IsEmpty ? array.Raw : array.Items as byte[];

        if (Frames < 1 || blocks < 1 || framesPerBlock is < 2 or > 256 || (long)blocks * (framesPerBlock - 1) < Frames - 1)
            throw new InvalidDataException($"a movement of {Frames} frames in {blocks} blocks of {framesPerBlock}");
        if (!(frameSeconds > 0f && frameSeconds < 10f) || MathF.Abs((Frames - 1) * frameSeconds - Duration) > 0.6f * frameSeconds + 0.001f * Duration)
            throw new InvalidDataException($"a movement of {Duration} s has {Frames} frames of {frameSeconds} s");
        if (maskSize < 4 * Tracks + clip.FloatTracks || maskSize > 4 * Tracks + clip.FloatTracks + 16)
            throw new InvalidDataException($"{maskSize} bytes say how {Tracks} tracks are kept");
        if (ClipFile.Int(animation, "endian") != 0)
            throw new InvalidDataException("the movement is written for another kind of computer");

        var offsets = ClipFile.Ints(animation, "blockOffsets");
        if (offsets.Length != blocks)
            throw new InvalidDataException($"{offsets.Length} places for {blocks} blocks");
        blockAt = new int[blocks + 1];
        for (var i = 0; i < blocks; i++)
        {
            if (offsets[i] < (i == 0 ? 0 : blockAt[i - 1] + maskSize) || offsets[i] + maskSize > data.Length || offsets[i] % 4 != 0)
                throw new InvalidDataException($"block {i} is at {offsets[i]} of {data.Length}");
            blockAt[i] = (int)offsets[i];
        }

        blockAt[blocks] = data.Length;
        places = new int[blocks][];
    }

    public void Sample(float time, ReadOnlySpan<bool> wanted, Span<QsTransform> into)
    {
        var frame = Math.Clamp(time / frameSeconds, 0f, Frames - 1);
        var block = Math.Min((int)(frame / (framesPerBlock - 1)), blocks - 1);
        var part = frame - block * (framesPerBlock - 1);
        var at = Places(block);
        var bytes = data.Span[..blockAt[block + 1]];
        var masks = bytes.Slice(blockAt[block], 4 * Tracks);
        for (var i = 0; i < Tracks; i++)
        {
            if (!wanted.IsEmpty && !wanted[i])
                continue;

            var how = masks[4 * i];
            var move = Vector(new Cursor(bytes, at[3 * i]), masks[4 * i + 1], (how & 3) != 0, 0f, part);
            var turn = Turn(new Cursor(bytes, at[3 * i + 1]), masks[4 * i + 2], how >> 2 & 15, part);
            var size = Vector(new Cursor(bytes, at[3 * i + 2]), masks[4 * i + 3], how >> 6 != 0, 1f, part);
            into[i] = new QsTransform(new Vector4(move, 0f), turn, new Vector4(size, 1f));
        }
    }

    public void Check()
    {
        var bytes = data.Span;
        for (var block = 0; block < blocks; block++)
        {
            var masks = bytes.Slice(blockAt[block], 4 * Tracks);
            var at = Places(block);
            for (var i = 0; i < Tracks; i++)
            {
                CheckVector(new Cursor(bytes, at[3 * i]), masks[4 * i + 1]);
                CheckVector(new Cursor(bytes, at[3 * i + 2]), masks[4 * i + 3]);
                var how = masks[4 * i] >> 2 & 15;
                if (masks[4 * i + 2] == 0)
                    continue;
                if (how is ThreeComp24 or Straight16)
                    throw new InvalidDataException($"the movement has a turn kept in a way that is not read ({how})");
                if (how != Whole)
                    continue;

                var turn = new Cursor(bytes, at[3 * i + 1]);
                var points = (masks[4 * i + 2] & 0xF0) != 0 ? turn.Curve().Points : 1;
                turn.Align(4);
                for (var k = 0; k < points; k++)
                    if (!(turn.Turn(Whole).LengthSquared() is > 0.5f and < 2f))
                        throw new InvalidDataException("the movement has a turn that is none");
            }
        }

        static void CheckVector(Cursor cursor, int mask)
        {
            if ((mask & 0xF0) != 0)
                cursor.Curve();
            cursor.Align(4);
            for (var axis = 0; axis < 3; axis++)
                for (var k = (mask >> axis & 1) != 0 ? 1 : (mask >> 4 + axis & 1) != 0 ? 2 : 0; k > 0; k--)
                    if (!float.IsFinite(cursor.Real()))
                        throw new InvalidDataException("the movement has numbers that are none");
        }
    }

    /// <summary> Goes past every track of a block once, checking that all of it lies in the block. </summary>
    private int[] Places(int block)
    {
        if (places[block] is { } known)
            return known;

        var made = new int[3 * Tracks];
        var cursor = new Cursor(data.Span[..blockAt[block + 1]], blockAt[block]);
        var masks = cursor.Take(maskSize);
        for (var i = 0; i < Tracks; i++)
        {
            var how = masks[4 * i];
            made[3 * i] = cursor.At;
            PassVector(ref cursor, masks[4 * i + 1], how & 3);
            made[3 * i + 1] = cursor.At;
            PassTurn(ref cursor, masks[4 * i + 2], how >> 2 & 15);
            made[3 * i + 2] = cursor.At;
            PassVector(ref cursor, masks[4 * i + 3], how >> 6);
        }

        return places[block] = made;
    }

    private static void PassVector(ref Cursor cursor, int mask, int how)
    {
        // A part that is one value and a curve at once, or a fourth part, no tool writes.
        if (how > 1 || (mask & 0x88) != 0 || (mask & mask >> 4 & 7) != 0)
            throw new InvalidDataException($"a track kept in a way that is not known ({how}, {mask:X})");

        var points = (mask & 0xF0) != 0 ? cursor.Curve().Points : 0;
        cursor.Align(4);
        cursor.Take(4 * BitOperations.PopCount((uint)mask & 7) + 8 * BitOperations.PopCount((uint)mask >> 4));
        if (points > 0)
            cursor.Take(points * BitOperations.PopCount((uint)mask >> 4) * (how + 1));
        cursor.Align(4);
    }

    private static void PassTurn(ref Cursor cursor, int mask, int how)
    {
        if (how > Whole)
            throw new InvalidDataException($"a turn kept in a way that is not known ({how})");
        if (mask == 0)
            return;

        var points = (mask & 0xF0) != 0 ? cursor.Curve().Points : 1;
        cursor.Align(TurnAlign(how));
        cursor.Take(points * TurnSize(how));
        cursor.Align(4);
    }

    private static int TurnSize(int how) => how switch { Polar32 => 4, ThreeComp40 => 5, ThreeComp48 => 6, ThreeComp24 => 3, Straight16 => 2, _ => 16 };

    private static int TurnAlign(int how) => how switch { Polar32 or Whole => 4, ThreeComp48 or Straight16 => 2, _ => 1 };

    /// <summary> A place or a size at a frame of the block. </summary>
    private static Vector3 Vector(Cursor cursor, int mask, bool wide, float rest, float frame)
    {
        if (mask == 0)
            return new Vector3(rest);

        Span<float> weights = stackalloc float[MostDegree + 1];
        var curve = default(Curve);
        var first = 0;
        if ((mask & 0xF0) != 0)
        {
            curve = cursor.Curve();
            first = curve.Weights(frame, weights);
        }

        cursor.Align(4);
        Span<float> value = stackalloc float[3];
        Span<float> range = stackalloc float[3];
        var curves = 0;
        for (var axis = 0; axis < 3; axis++)
        {
            value[axis] = rest;
            if ((mask >> axis & 1) != 0)
            {
                value[axis] = cursor.Real();
            }
            else if ((mask >> 4 + axis & 1) != 0)
            {
                value[axis] = cursor.Real();
                range[axis] = cursor.Real() - value[axis];
                curves++;
            }
        }

        if (curves == 0)
            return new Vector3(value);

        // The points lie one after another, each with only the parts that are curves.
        var size = wide ? 2 : 1;
        var points = cursor.Take(curve.Points * curves * size);
        var nth = 0;
        for (var axis = 0; axis < 3; axis++)
        {
            if ((mask >> 4 + axis & 1) == 0)
                continue;

            var sum = 0f;
            for (var k = 0; k <= curve.Degree; k++)
            {
                var at = ((first + k) * curves + nth) * size;
                sum += weights[k] * (wide ? BinaryPrimitives.ReadUInt16LittleEndian(points[at..]) / 65535f : points[at] / 255f);
            }

            value[axis] += range[axis] * sum;
            nth++;
        }

        return new Vector3(value);
    }

    /// <summary> A turn at a frame of the block. </summary>
    private static Quaternion Turn(Cursor cursor, int mask, int how, float frame)
    {
        if (mask == 0)
            return Quaternion.Identity;

        if ((mask & 0xF0) == 0)
        {
            cursor.Align(TurnAlign(how));
            return Quaternion.Normalize(cursor.Turn(how));
        }

        Span<float> weights = stackalloc float[MostDegree + 1];
        var curve = cursor.Curve();
        var first = curve.Weights(frame, weights);
        cursor.Align(TurnAlign(how));
        cursor.Take(first * TurnSize(how));
        var sum = default(Quaternion);
        for (var k = 0; k <= curve.Degree; k++)
            sum += cursor.Turn(how) * weights[k];

        var length = sum.Length();
        return length > 1e-6f ? sum * (1f / length) : Quaternion.Identity;
    }

    /// <summary> A curve's shape: its knots, in frames, and how many points it goes along. </summary>
    private readonly ref struct Curve(ReadOnlySpan<byte> knots, int points, int degree)
    {
        private readonly ReadOnlySpan<byte> knots = knots;
        public readonly int Points = points;
        public readonly int Degree = degree;

        /// <summary> How much each of the Degree + 1 points counts at a frame, and the first of them (Cox and de Boor). </summary>
        public int Weights(float frame, Span<float> weights)
        {
            var (low, high) = (Degree, Points - 1);
            frame = Math.Clamp(frame, knots[low], knots[high + 1]);
            // The last span that begins at or before the frame and is not empty.
            var span = high;
            while (span > low && (knots[span] > frame || knots[span] == knots[span + 1]))
                span--;

            weights[0] = 1f;
            for (var d = 1; d <= Degree; d++)
            {
                var kept = 0f;
                for (var k = 0; k < d; k++)
                {
                    float after = knots[span + k + 1], before = knots[span + 1 - d + k];
                    var share = after > before ? weights[k] / (after - before) : 0f;
                    weights[k] = kept + (after - frame) * share;
                    kept = (frame - before) * share;
                }

                weights[d] = kept;
            }

            return span - Degree;
        }
    }

    /// <summary> Reads on through the data, never past its end. </summary>
    private ref struct Cursor(ReadOnlySpan<byte> bytes, int at)
    {
        private readonly ReadOnlySpan<byte> bytes = bytes;
        public int At = at;

        public ReadOnlySpan<byte> Take(int count)
        {
            if (count < 0 || count > bytes.Length - At)
                throw new InvalidDataException("the movement ends too early");
            var taken = bytes.Slice(At, count);
            At += count;
            return taken;
        }

        public void Align(int to) => At = At + to - 1 & -to;

        public float Real() => BinaryPrimitives.ReadSingleLittleEndian(Take(4));

        public Curve Curve()
        {
            var head = Take(3);
            var points = BinaryPrimitives.ReadUInt16LittleEndian(head) + 1;
            int degree = head[2];
            if (degree is < 1 or > MostDegree || points <= degree)
                throw new InvalidDataException($"a curve of degree {degree} with {points} points");

            var knots = Take(points + degree + 1);
            for (var i = 1; i < knots.Length; i++)
                if (knots[i] < knots[i - 1])
                    throw new InvalidDataException("a curve that goes back in time");
            return new Curve(knots, points, degree);
        }

        /// <summary> One squeezed turn, not yet at length 1. </summary>
        public Quaternion Turn(int how)
        {
            switch (how)
            {
                case ThreeComp40:
                {
                    var b = Take(5);
                    var bits = BinaryPrimitives.ReadUInt32LittleEndian(b) | (ulong)b[4] << 32;
                    return Three((int)(bits & 0xFFF) - 2047, (int)(bits >> 12 & 0xFFF) - 2047, (int)(bits >> 24 & 0xFFF) - 2047, 2047f, (int)(bits >> 36 & 3), (bits >> 38 & 1) != 0);
                }
                case ThreeComp48:
                {
                    var b = Take(6);
                    int x = BinaryPrimitives.ReadUInt16LittleEndian(b), y = BinaryPrimitives.ReadUInt16LittleEndian(b[2..]), z = BinaryPrimitives.ReadUInt16LittleEndian(b[4..]);
                    return Three((x & 0x7FFF) - 16383, (y & 0x7FFF) - 16383, (z & 0x7FFF) - 16383, 16383f, y >> 15 << 1 | x >> 15, z >> 15 != 0);
                }
                case Polar32:
                    return Polar(BinaryPrimitives.ReadUInt32LittleEndian(Take(4)));
                case Whole:
                    return new Quaternion(Real(), Real(), Real(), Real());
                default:
                    throw new InvalidDataException($"a turn kept in a way that is not read ({how})");
            }
        }

        /// <summary> The three smaller parts of a turn; the largest, whose place is <paramref name="missing"/>, follows from the length being 1. </summary>
        private static Quaternion Three(int a, int b, int c, float most, int missing, bool negative)
        {
            const float half = 0.70710678f;
            var (x, y, z) = (a * half / most, b * half / most, c * half / most);
            var w = MathF.Sqrt(MathF.Max(1f - x * x - y * y - z * z, 0f));
            if (negative)
                w = -w;
            return missing switch { 0 => new Quaternion(w, x, y, z), 1 => new Quaternion(x, w, y, z), 2 => new Quaternion(x, y, w, z), _ => new Quaternion(x, y, z, w) };
        }

        /// <summary> A turn as 10 bits for its last part and 18 for the way the others point: a square spiral, whose ring says how far from the pole and whose step how far round it. Four signs on top. </summary>
        private static Quaternion Polar(uint bits)
        {
            var last = (bits >> 18 & 0x3FF) / 1023f;
            last = 1f - last * last;
            var spiral = (float)(bits & 0x3FFFF);
            var ring = MathF.Floor(MathF.Sqrt(spiral));
            var round = ring > 0f ? MathF.PI / 4f * (spiral - ring * ring) / ring : 0f;
            var down = ring * (MathF.PI / 2f / 511f);
            var rest = MathF.Sqrt(MathF.Max(1f - last * last, 0f));
            var (sinDown, cosDown) = MathF.SinCos(down);
            var (sinRound, cosRound) = MathF.SinCos(round);
            float Sign(int bit) => (bits >> bit & 1) != 0 ? -1f : 1f;
            return new Quaternion(sinDown * cosRound * rest * Sign(28), sinDown * sinRound * rest * Sign(29), cosDown * rest * Sign(30), last * Sign(31));
        }
    }
}
