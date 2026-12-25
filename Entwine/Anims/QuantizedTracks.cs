using System;
using System.Buffers.Binary;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using Entwine.Cum;

namespace Entwine.Anims;

/// <summary> hkaQuantizedAnimation: whole frames one after another, in which places and sizes are numbers of 16 bits between a lowest and a highest of their own, and turns are
/// the three smallest parts of a quaternion in 48 bits. What does not move is written once, and what is as the skeleton rests is left out altogether: it is taken from the body.
/// <para> The data begins with a header: its size, how much there is of each kind, where its lists begin, a byte per bone that says whether it is moved, then the lists.
/// Numbers are named by where they are in the pose: twelve per bone (place, turn, size, four each), and turns by the fours. </para>
/// <para> It was worked out from clips that mods have in this format and in a plain one as well, and people who read other games' clips came to the same. What was never seen
/// in a mod is refused, not guessed. </para> </summary>
internal sealed class QuantizedTracks : IClipTracks
{
    private const int FixedHeader = 40, PerBone = 12, Full = 0xFF;

    /// <summary> The kinds of things a track has: three numbers of its place, its turn, and three numbers of its size. </summary>
    private const int Kinds = 7, TurnKind = 3;

    /// <summary> A part of a turn has 15 bits, of which the middle is 0. The step is Havok's own, a little over what the largest of three parts needs. </summary>
    private const int PartMask = 0x7FFF, PartZero = 0x3FFF;
    private const float PartStep = 0.000043161f;

    private readonly ReadOnlyMemory<byte> data;
    private readonly int header, frameSize;

    /// <summary> Every track as it is without what moves. </summary>
    private readonly QsTransform[] still;

    /// <summary> For each kind of thing of each track, which of a frame's columns it is: -1 when it does not move. Numbers and turns have their own columns. </summary>
    private readonly short[] columns;
    private readonly float[] lowest, steps;

    public int Tracks { get; }
    public int Frames { get; }
    public float Duration { get; }

    /// <summary> How many things (numbers, and turns as one) are left out of the file because they are as the skeleton rests. Without a body those are made up. </summary>
    public int AtRest { get; }

    /// <param name="clip"> The clip. </param>
    /// <param name="body"> The body it was made on, for what the file leaves out; null to only look the movement through. </param>
    public QuantizedTracks(Clip clip, ClipBody? body)
    {
        Tracks = clip.Tracks;
        Duration = clip.Duration;
        data = clip.Animation.Get("data") is not HkArray array ? default : !array.Raw.IsEmpty ? array.Raw : array.Items as byte[];
        if (data.Length < FixedHeader || Tracks < 1 || ClipFile.Int(clip.Animation, "endian") != 0)
            throw new InvalidDataException($"a movement of {Tracks} tracks in {data.Length} bytes");

        var all = data.Span;
        int U16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(data.Span[at..]);
        header = U16(0);
        int bones = U16(2), floats = U16(4);
        Frames = U16(6);
        var seconds = BinaryPrimitives.ReadSingleLittleEndian(all[8..]);
        int stillNumbers = U16(12), stillTurns = U16(14), numbers = U16(20), turns = U16(22);
        if (floats != 0 || clip.FloatTracks != 0 || U16(16) + U16(18) + U16(24) + U16(26) != 0)
            throw new InvalidDataException("the movement has numbers of a kind that is not known in this format");
        frameSize = U16(28);
        int stillList = U16(30), list = U16(32), stillValues = U16(34), lowestAt = U16(36), stepsAt = U16(38);

        // One part follows the other, each on its own round place, so every one of these numbers can be told from the counts.
        if (Frames < 1 || bones < Tracks || !(MathF.Abs(seconds - Duration) <= 0.001f)
            || stillList != Round(FixedHeader + bones, 2) || list != stillList + 2 * (stillNumbers + stillTurns) || stillValues != Round(list + 2 * (numbers + turns), 16)
            || lowestAt != Round(stillValues + 4 * stillNumbers + 6 * stillTurns, 16) || stepsAt != Round(lowestAt + 4 * numbers, 16) || header != Round(stepsAt + 4 * numbers, 16)
            || frameSize != Round(2 * numbers + 6 * turns, 16) || data.Length != RoundLong(header + (long)Frames * frameSize, 64))
            throw new InvalidDataException("the header of the movement does not add up");

        var trackOf = new int[bones];
        Array.Fill(trackOf, -1);
        for (var i = 0; i < Tracks; i++)
        {
            if (clip.Bones[i] >= bones || trackOf[clip.Bones[i]] >= 0)
                throw new InvalidDataException($"track {i} moves bone {clip.Bones[i]} of {bones}");
            trackOf[clip.Bones[i]] = i;
        }

        for (var bone = 0; bone < bones; bone++)
            if (all[FixedHeader + bone] != (trackOf[bone] >= 0 ? Full : 0))
                throw new InvalidDataException($"the movement is not sure whether bone {bone} moves");

        still = new QsTransform[Tracks];
        Array.Fill(still, QsTransform.Identity);
        if (body != null)
            for (var i = 0; i < Tracks; i++)
                if (clip.Bones[i] < body.Rest.Length)
                    still[i] = body.Rest[clip.Bones[i]];

        columns = new short[Kinds * Tracks];
        Array.Fill(columns, (short)-1);
        var seen = new bool[Kinds * Tracks];
        for (var i = 0; i < stillNumbers; i++)
            Set(ref still[Number(U16(stillList + 2 * i), out var kind)], kind, Finite(BinaryPrimitives.ReadSingleLittleEndian(all[(stillValues + 4 * i)..])));
        for (var i = 0; i < stillTurns; i++)
        {
            var bytes = all[(stillValues + 4 * stillNumbers + 6 * i)..];
            if (!LeavesOutTheLargest(bytes))
                throw new InvalidDataException("the movement has a turn that is none");
            ref var track = ref still[Whole(U16(stillList + 2 * (stillNumbers + i)))];
            track = track with { Rotation = Turn(bytes) };
        }

        lowest = MemoryMarshal.Cast<byte, float>(all.Slice(lowestAt, 4 * numbers)).ToArray();
        steps = MemoryMarshal.Cast<byte, float>(all.Slice(stepsAt, 4 * numbers)).ToArray();
        for (var i = 0; i < numbers; i++)
        {
            var track = Number(U16(list + 2 * i), out var kind);
            columns[Kinds * track + kind] = (short)i;
            if (!(steps[i] >= 0f && float.IsFinite(lowest[i] + ushort.MaxValue * steps[i])))
                throw new InvalidDataException("the movement has numbers that are none");
        }

        for (var i = 0; i < turns; i++)
            columns[Kinds * Whole(U16(list + 2 * (numbers + i))) + TurnKind] = (short)i;

        // What is left out is the body's rest: with a movement that is put on top of another one that would count twice, and none like it was ever seen.
        for (var i = 0; i < seen.Length; i++)
        {
            if (seen[i])
                continue;
            AtRest++;
            if (body != null && clip.Bones[i / Kinds] >= body.Rest.Length)
                throw new InvalidDataException($"the movement counts on the rest of bone {clip.Bones[i / Kinds]}, and the body has {body.Rest.Length}");
        }

        if (AtRest > 0 && clip.Additive)
            throw new InvalidDataException("the movement goes on top of another one and leaves something out, and what that means is not known");
        return;

        // Which track a place in the pose belongs to, and which of its things that is. Each can only be named once.
        int Number(int at, out int kind)
        {
            var within = at % PerBone;
            kind = within is < 3 ? within : within is >= 8 and < 11 ? within - 4 : throw new InvalidDataException($"the movement names number {at}, which is no place or size");
            return Own(at / PerBone, kind);
        }

        int Whole(int four) => four % 3 == 1 ? Own(four / 3, TurnKind) : throw new InvalidDataException($"the movement names turn {four}, which is none");

        int Own(int bone, int kind)
        {
            var track = bone < bones ? trackOf[bone] : -1;
            if (track < 0 || seen[Kinds * track + kind])
                throw new InvalidDataException($"the movement moves bone {bone} out of turn");
            seen[Kinds * track + kind] = true;
            return track;
        }
    }

    private static int Round(int size, int to) => (size + to - 1) / to * to;

    private static long RoundLong(long size, int to) => (size + to - 1) / to * to;

    private static float Finite(float value) => float.IsFinite(value) ? value : throw new InvalidDataException("the movement has numbers that are none");

    private static void Set(ref QsTransform t, int kind, float value)
    {
        var (move, size) = (t.Translation, t.Scale);
        if (kind < TurnKind)
            move[kind] = value;
        else
            size[kind - TurnKind - 1] = value;
        t = t with { Translation = move, Scale = size };
    }

    public void Sample(float time, ReadOnlySpan<bool> wanted, Span<QsTransform> into)
    {
        var at = Duration > 0f && Frames > 1 ? Math.Clamp(time / Duration, 0f, 1f) * (Frames - 1) : 0f;
        var first = Math.Min((int)at, Frames - 1);
        var part = at - first;
        var before = Frame(first);
        var after = Frame(Math.Min(first + 1, Frames - 1));
        for (var i = 0; i < Tracks; i++)
        {
            if (!wanted.IsEmpty && !wanted[i])
                continue;

            var result = still[i];
            var own = columns.AsSpan(Kinds * i, Kinds);
            for (var kind = 0; kind < Kinds; kind++)
            {
                if (own[kind] < 0)
                    continue;

                if (kind == TurnKind)
                {
                    var column = 2 * steps.Length + 6 * own[kind];
                    var turn = Turn(before[column..]);
                    result = result with { Rotation = part > 0f ? Quaternion.Lerp(turn, Turn(after[column..]), part) : turn };
                    continue;
                }

                var a = BinaryPrimitives.ReadUInt16LittleEndian(before[(2 * own[kind])..]);
                var b = BinaryPrimitives.ReadUInt16LittleEndian(after[(2 * own[kind])..]);
                Set(ref result, kind, lowest[own[kind]] + steps[own[kind]] * (a + (b - a) * part));
            }

            into[i] = result;
        }
    }

    private ReadOnlySpan<byte> Frame(int frame) => data.Span.Slice(header + frame * frameSize, frameSize);

    /// <summary> Three parts of 15 bits. The two top bits of the first two say which part was left out, the largest, and the one of the third whether that one is below 0. </summary>
    private static Quaternion Turn(ReadOnlySpan<byte> bytes)
    {
        int a = BinaryPrimitives.ReadUInt16LittleEndian(bytes), b = BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]), c = BinaryPrimitives.ReadUInt16LittleEndian(bytes[4..]);
        var parts = new Vector3((a & PartMask) - PartZero, (b & PartMask) - PartZero, (c & PartMask) - PartZero) * PartStep;
        var largest = MathF.Sqrt(MathF.Max(0f, 1f - parts.LengthSquared()));
        if ((c & ~PartMask) != 0)
            largest = -largest;
        return Quaternion.Normalize((a >> 15 | b >> 15 << 1) switch
        {
            0 => new Quaternion(largest, parts.X, parts.Y, parts.Z),
            1 => new Quaternion(parts.X, largest, parts.Y, parts.Z),
            2 => new Quaternion(parts.X, parts.Y, largest, parts.Z),
            _ => new Quaternion(parts.X, parts.Y, parts.Z, largest),
        });
    }

    /// <summary> The lists were looked at when it was opened. What is left are the turns: the part that is left out has to come out as the largest of the four. </summary>
    public void Check()
    {
        for (var frame = 0; frame < Frames; frame++)
        {
            var bytes = Frame(frame)[(2 * steps.Length)..];
            for (var i = 0; i < Tracks; i++)
                if (columns[Kinds * i + TurnKind] is >= 0 and var column && !LeavesOutTheLargest(bytes[(6 * column)..]))
                    throw new InvalidDataException("the movement has a turn that is none");
        }
    }

    private static bool LeavesOutTheLargest(ReadOnlySpan<byte> bytes)
    {
        var turn = Turn(bytes);
        var left = (BinaryPrimitives.ReadUInt16LittleEndian(bytes) >> 15 | BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]) >> 15 << 1) switch { 0 => turn.X, 1 => turn.Y, 2 => turn.Z, _ => turn.W };
        var most = MathF.Max(MathF.Max(MathF.Abs(turn.X), MathF.Abs(turn.Y)), MathF.Max(MathF.Abs(turn.Z), MathF.Abs(turn.W)));
        return MathF.Abs(left) >= most - 0.001f;
    }
}
