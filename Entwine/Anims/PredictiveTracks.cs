using System;
using System.Buffers.Binary;
using System.IO;
using System.Numerics;
using Entwine.Cum;

namespace Entwine.Anims;

/// <summary> hkaPredictiveCompressedAnimation: every bone has nine numbers a frame (place, turn, size), each a whole number of 14 bits, and only how far each is from what
/// the three before it foretell is written, in as few bits as that takes.
/// <para> The clip is cut into blocks of 16 frames that begin 15 apart, so the last frame of one is the first of the next. A block begins from nothing: its frames before the
/// first count as 0. The numbers of a block come in groups of 16: a byte for each that says how long its two halves are (high four bits for frames 0 to 7, low four for
/// 8 to 15, each one less than the bytes), then the halves one after another. A half is one long number, highest byte first, and is read from its low end: four bits that
/// say how wide the next two values are, those two values, and so on. </para>
/// <para> A turn is kept as x, y and z of the quaternion shrunk until its four parts add up to 1; w is what is left, and is never below 0. </para>
/// <para> No description of this format was found; it was worked out from clips that mods have in this format and in a plain one as well. What was never seen there is refused,
/// not guessed. The last block that was needed is kept worked out, so one of these is for one thread. </para> </summary>
internal sealed class PredictiveTracks : IClipTracks
{
    private const int BlockFrames = 16, BlockStep = 15, GroupSize = 16, Numbers = 9;

    /// <summary> The widest value: they are of 14 bits, and what goes past the end comes back in at the other. </summary>
    private const int Bits = 14, Half = 1 << (Bits - 1), Mask = (1 << Bits) - 1;

    /// <summary> The numbers of turns mostly have a fixed range, -1 to 1. The others have a middle and a step of their own in the file. </summary>
    private const float FixedStep = 1f / (Half - 1);

    /// <summary> Which part of the whole numbers beside the data is what. </summary>
    private const int BlockEnds = 0, FloatBlocks = 1, MovingBones = 2, FixedRange = 3, MovingNumbers = 4, MovingFloats = 5, StillNumbers = 6, StillFloats = 7, TurnsToMend = 8, Lists = 9;

    private readonly ReadOnlyMemory<byte> data;
    private readonly int[] ends;
    private readonly int numbers;

    /// <summary> For each nine numbers, the track they are of. </summary>
    private readonly int[] trackOf;
    private readonly float[] steps, middles;

    /// <summary> The numbers of one block, frame after frame, and which block that is. </summary>
    private readonly short[] values;
    private int held = -1;

    public int Tracks { get; }
    public int Frames { get; }
    public float Duration { get; }

    public PredictiveTracks(Clip clip)
    {
        var animation = clip.Animation;
        Tracks = clip.Tracks;
        Duration = clip.Duration;
        Frames = ClipFile.Int(animation, "numFrames");
        data = animation.Get("compressedData") is not HkArray array ? default : !array.Raw.IsEmpty ? array.Raw : array.Items as byte[];

        var whole = ClipFile.Ints(animation, "intData");
        var bones = ClipFile.Int(animation, "numBones");
        if (Tracks < 1 || Frames < 1 || bones < Tracks || bones > ClipFile.MostTracks)
            throw new InvalidDataException($"a movement of {Tracks} tracks, {bones} bones and {Frames} frames");
        if (clip.FloatTracks != 0 || ClipFile.Int(animation, "numFloatSlots") != 0)
            throw new InvalidDataException("the movement has loose numbers, and how this format keeps them is not known");

        var places = Places(animation, "intArrayOffsets", Lists, whole.Length);
        ReadOnlySpan<long> List(int list) => whole.AsSpan(places[list]..places[list + 1]);
        if (List(FloatBlocks).Length + List(MovingFloats).Length + List(StillNumbers).Length + List(StillFloats).Length != 0)
            throw new InvalidDataException("the movement keeps some of its numbers in a way that is not known");

        // Every bone that moves has all nine of its numbers, bone after bone, and those bones are the ones the tracks are bound to.
        var moving = List(MovingNumbers);
        numbers = moving.Length;
        if (numbers != Numbers * Tracks || List(MovingBones).Length != (bones + 15) / 16 || List(FixedRange).Length != (numbers + 15) / 16 || List(TurnsToMend).Length < Tracks)
            throw new InvalidDataException($"a movement of {Tracks} tracks with {numbers} numbers");
        var bound = new int[bones];
        Array.Fill(bound, -1);
        for (var i = 0; i < Tracks; i++)
        {
            if (clip.Bones[i] >= bones || bound[clip.Bones[i]] >= 0)
                throw new InvalidDataException($"track {i} moves bone {clip.Bones[i]} of {bones}");
            bound[clip.Bones[i]] = i;
        }

        trackOf = new int[Tracks];
        var at = 0;
        for (var bone = 0; bone < bones; bone++)
        {
            if (Bit(List(MovingBones), bone) != bound[bone] >= 0)
                throw new InvalidDataException($"the movement is not sure whether bone {bone} moves");
            if (bound[bone] < 0)
                continue;

            if (List(TurnsToMend)[at] != bone)
                throw new InvalidDataException($"the turn of bone {bone} is not where it is expected");
            for (var k = 0; k < Numbers; k++)
                if (moving[Numbers * at + k] != 12 * bone + 4 * (k / 3) + k % 3)
                    throw new InvalidDataException($"number {k} of bone {bone} is not where it is expected");
            trackOf[at++] = bound[bone];
        }

        ReadRanges(animation, List(FixedRange), out steps, out middles);
        ends = ReadEnds(List(BlockEnds));
        values = new short[BlockFrames * numbers];
    }

    /// <summary> Where the parts of an array begin, and its end. </summary>
    private static int[] Places(HkObject animation, string member, int parts, int length)
    {
        var from = ClipFile.Ints(animation, member);
        if (from.Length != parts)
            throw new InvalidDataException($"{member} has {from.Length} parts, not {parts}");
        var places = new int[parts + 1];
        places[parts] = length;
        for (var i = 0; i < parts; i++)
        {
            if (from[i] < (i == 0 ? 0 : places[i - 1]) || from[i] > length)
                throw new InvalidDataException($"part {i} of {member} is at {from[i]} of {length}");
            places[i] = (int)from[i];
        }

        return places;
    }

    private static bool Bit(ReadOnlySpan<long> list, int at) => (list[at >> 4] >> (at & 15) & 1) != 0;

    /// <summary> The step and middle of every number: the file has them one after another for those without a fixed range, first all steps, then all middles. </summary>
    private void ReadRanges(HkObject animation, ReadOnlySpan<long> isFixed, out float[] step, out float[] middle)
    {
        const int still = 0, stepsPart = 1, middlesPart = 2, parts = 3;
        var floats = ClipFile.Floats(animation, "floatData");
        var places = Places(animation, "floatArrayOffsets", parts, floats.Length);
        var own = 0;
        step = new float[numbers];
        middle = new float[numbers];
        for (var i = 0; i < numbers; i++)
            if (!Bit(isFixed, i))
                own++;
        if (places[stepsPart] != places[still] || places[middlesPart] - places[stepsPart] != own || places[parts] - places[middlesPart] < own)
            throw new InvalidDataException($"{own} numbers with {places[middlesPart] - places[stepsPart]} steps");

        var at = 0;
        for (var i = 0; i < numbers; i++)
        {
            if (Bit(isFixed, i))
            {
                step[i] = FixedStep;
                continue;
            }

            step[i] = floats[places[stepsPart] + at];
            middle[i] = floats[places[middlesPart] + at++];
            if (!(step[i] >= 0f && float.IsFinite(step[i]) && float.IsFinite(middle[i])))
                throw new InvalidDataException("the movement has numbers that are none");
        }
    }

    /// <summary> Where each block ends, 32 bits each in two halves, low one first. </summary>
    private int[] ReadEnds(ReadOnlySpan<long> list)
    {
        var blocks = (Frames - 1) / BlockStep + 1;
        if (list.Length != 2 * blocks)
            throw new InvalidDataException($"{list.Length / 2} blocks for {Frames} frames");

        // Not even a block in which nothing moves is smaller than this.
        var least = (numbers + GroupSize - 1) / GroupSize * 3 * GroupSize;
        var places = new int[blocks];
        for (var i = 0; i < blocks; i++)
        {
            var end = list[2 * i] | list[2 * i + 1] << 16;
            if (list[2 * i] is < 0 or > ushort.MaxValue || list[2 * i + 1] is < 0 or > ushort.MaxValue || end > data.Length || end - (i == 0 ? 0 : places[i - 1]) < least)
                throw new InvalidDataException($"block {i} ends at {end} of {data.Length}");
            places[i] = (int)end;
        }

        if (places[^1] != data.Length)
            throw new InvalidDataException($"the last block ends at {places[^1]} of {data.Length}");
        return places;
    }

    public void Sample(float time, ReadOnlySpan<bool> wanted, Span<QsTransform> into)
    {
        var at = Duration > 0f && Frames > 1 ? Math.Clamp(time / Duration, 0f, 1f) * (Frames - 1) : 0f;
        var first = Math.Min((int)at, Frames - 1);
        var part = at - first;
        var block = first / BlockStep;
        Hold(block);
        first -= block * BlockStep;
        for (var i = 0; i < Tracks; i++)
        {
            var track = trackOf[i];
            if (!wanted.IsEmpty && !wanted[track])
                continue;

            var before = Transform(first, Numbers * i);
            if (part <= 0f)
            {
                into[track] = before;
                continue;
            }

            // The frame after is in the same block: that is what the shared frame is for.
            var after = Transform(first + 1, Numbers * i);
            into[track] = new QsTransform(Vector4.Lerp(before.Translation, after.Translation, part), Quaternion.Lerp(before.Rotation, after.Rotation, part),
                Vector4.Lerp(before.Scale, after.Scale, part));
        }
    }

    private QsTransform Transform(int frame, int number) =>
        new(new Vector4(Three(frame, number), 0f), Turn(Three(frame, number + 3)), new Vector4(Three(frame, number + 6), 1f));

    private Vector3 Three(int frame, int number) => new(One(frame, number), One(frame, number + 1), One(frame, number + 2));

    private float One(int frame, int number) => middles[number] + steps[number] * values[frame * numbers + number];

    private static Quaternion Turn(Vector3 v) => Quaternion.Normalize(new Quaternion(v, Rest(v)));

    /// <summary> The w of a turn whose parts add up to 1. </summary>
    private static float Rest(Vector3 v) => 1f - MathF.Abs(v.X) - MathF.Abs(v.Y) - MathF.Abs(v.Z);

    /// <summary> Works a block out, unless it is the one that is there already. </summary>
    private void Hold(int block)
    {
        if (held == block)
            return;

        // Not whole until it is done: a block that turns out to be broken halfway must not pass for one the next time.
        held = -1;
        var from = block == 0 ? 0 : ends[block - 1];
        var bytes = data.Span[from..ends[block]];
        var frames = Math.Min(BlockFrames, Frames - block * BlockStep);
        var at = 0;
        Span<int> jumps = stackalloc int[BlockFrames];
        for (var group = 0; group < numbers; group += GroupSize)
        {
            if (at > bytes.Length - GroupSize)
                throw Broken(block);
            var sizes = bytes.Slice(at, GroupSize);
            at += GroupSize;
            for (var i = 0; i < GroupSize; i++)
            {
                var early = (sizes[i] >> 4) + 1;
                var late = (sizes[i] & 15) + 1;
                if (at > bytes.Length - early - late)
                    throw Broken(block);
                // The last group is filled up with numbers that are nobody's, and those are 0.
                var real = group + i < numbers;
                if (!Read(bytes.Slice(at, early), jumps[..8], real ? Math.Min(frames, 8) : 0) || !Read(bytes.Slice(at + early, late), jumps[8..], real ? Math.Max(frames - 8, 0) : 0))
                    throw Broken(block);
                at += early + late;
                if (real)
                    AddUp(jumps[..frames], group + i);
            }
        }

        if (at != bytes.Length)
            throw Broken(block);
        held = block;
    }

    private static InvalidDataException Broken(int block) => new($"block {block} of the movement does not add up");

    /// <summary> Reads the values of half a block, for as many frames as it has: two at a time, so there can be one too many. They must fill the bytes exactly, with nothing but
    /// zeros in what is left of the first; false when they do not. </summary>
    private static bool Read(ReadOnlySpan<byte> bytes, Span<int> into, int frames)
    {
        Span<byte> all = stackalloc byte[16];
        all.Clear();
        bytes.CopyTo(all[(16 - bytes.Length)..]);
        var high = BinaryPrimitives.ReadUInt64BigEndian(all);
        var low = BinaryPrimitives.ReadUInt64BigEndian(all[8..]);
        var used = 0;
        for (var i = 0; i < frames; i += 2)
        {
            var width = Take(4);
            if (width > Bits || used + 2 * width > 8 * bytes.Length)
                return false;
            into[i] = Signed(width);
            into[i + 1] = Signed(width);
        }

        return bytes.Length == Math.Max(1, (used + 7) / 8) && (high | low) == 0;

        int Signed(int width) => width == 0 ? 0 : Take(width) << (32 - width) >> (32 - width);

        int Take(int width)
        {
            var value = (int)(low & (1ul << width) - 1);
            low = low >> width | high << (64 - width);
            high >>= width;
            used += width;
            return value;
        }
    }

    /// <summary> Each value is how far the number is from where a curve through the three before it would go. </summary>
    private void AddUp(ReadOnlySpan<int> jumps, int number)
    {
        int one = 0, two = 0, three = 0;
        for (var i = 0; i < jumps.Length; i++)
        {
            var value = ((jumps[i] + 3 * (one - two) + three + Half) & Mask) - Half;
            values[i * numbers + number] = (short)value;
            (three, two, one) = (two, one, value);
        }
    }

    /// <summary> Besides what is looked at when a block is worked out (every number fills its bytes exactly), two things only a movement that is read rightly has: the frame that
    /// two blocks share is the same in both to the last digit, and no turn has parts that add up to more than 1. </summary>
    public void Check()
    {
        var last = new short[numbers];
        for (var block = 0; block < ends.Length; block++)
        {
            Hold(block);
            if (block > 0 && !values.AsSpan(0, numbers).SequenceEqual(last))
                throw new InvalidDataException($"block {block} of the movement does not go on where the one before it ended");
            if (block < ends.Length - 1)
                values.AsSpan((BlockFrames - 1) * numbers, numbers).CopyTo(last);

            var frames = Math.Min(BlockFrames, Frames - block * BlockStep);
            for (var frame = 0; frame < frames; frame++)
                for (var i = 0; i < Tracks; i++)
                    if (Rest(Three(frame, Numbers * i + 3)) < -TurnSlack)
                        throw new InvalidDataException("the movement has a turn that is none");
        }
    }

    /// <summary> Three parts rounded to whole steps can come out this much over 1. </summary>
    private const float TurnSlack = 2f * FixedStep;
}
