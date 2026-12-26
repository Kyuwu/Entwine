using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Cum;

namespace Entwine.Tests;

/// <summary> The readers of predictive and quantized clips, on clips made here: read back as they were made, and everything that does not add up refused.
/// Whether the readers have the formats themselves right is measured on real clips, by the word "anims-formats". </summary>
internal static class AnimsFormatsTests
{
    /// <summary> The bones the made-up clips move, on a body of nine: with holes in between, and one more group of numbers than is full. </summary>
    private static readonly int[] Bones = [1, 2, 3, 5, 7];
    private const int BodyBones = 9;

    public static void Run(T t)
    {
        foreach (var frames in new[] { 1, 2, 7, 8, 9, 15, 16, 17, 30, 31, 32, 47 })
        {
            // The steps of turns with the fixed range are coarse: half a step off in all three parts is up to 0.045 degrees.
            ReadBack(t, "predictive", frames, Predictive(Made(frames)), 0.045f, 0.00005f);
            ReadBack(t, "quantized", frames, Quantized(Made(frames)), 0.02f, 0.00005f);
        }

        ReadBack(t, "predictive, turns with a range of their own", 40, Predictive(Made(40), fixedTurns: false), 0.03f, 0.00005f);
        Between(t);
        Swinging(t);
        AtRest(t);
        Noticed(t);
        Refused(t);
        Hostile(t);
    }

    // ---- a movement ----

    private static QsTransform[][] Made(int frames)
    {
        var made = new QsTransform[frames][];
        for (var f = 0; f < frames; f++)
        {
            made[f] = new QsTransform[Bones.Length];
            for (var i = 0; i < Bones.Length; i++)
            {
                var at = 0.21f * f + i;
                var axis = Vector3.Normalize(new Vector3(MathF.Sin(i + 1f), MathF.Cos(2f * i), 0.3f * i - 0.5f));
                // Track 3 turns all the way round, so its w goes past 0, and track 4 stands still.
                var turn = Quaternion.CreateFromAxisAngle(axis, i == 3 ? 0.4f * f : i == 4 ? 0.7f : 0.8f * MathF.Sin(at));
                var move = i == 4 ? new Vector3(0.1f, 0f, -0.2f) : new Vector3(0.1f * MathF.Sin(at), 0.2f * i, 0.05f * MathF.Cos(3f * at));
                made[f][i] = new QsTransform(new Vector4(move, 0f), turn, new Vector4(1f, i == 2 ? 1f + 0.1f * MathF.Sin(at) : 1f, 1f, 1f));
            }
        }

        return made;
    }

    private static void ReadBack(T t, string kind, int frames, Clip clip, float degrees, float metres)
    {
        var made = Made(frames);
        var tracks = ClipTracks.Open(clip, null)!;
        tracks.Check();
        t.Check($"{kind}, {frames} frames: as many frames and tracks as were made", tracks.Frames == frames && tracks.Tracks == Bones.Length);

        var into = new QsTransform[Bones.Length];
        float turn = 0f, move = 0f;
        // Backwards too: a block that comes again has to be the same one.
        foreach (var f in Enumerable.Range(0, frames).Concat(Enumerable.Range(0, frames).Reverse()))
        {
            tracks.Sample(TimeOf(tracks, f), default, into);
            Apart(made[f], into, ref turn, ref move);
        }

        t.Check($"{kind}, {frames} frames: every frame comes back within {degrees} degrees and {metres * 1000f:F2} mm (got {turn:F4}, {move * 1000f:F4})", turn < degrees && move < metres);
    }

    private static float TimeOf(IClipTracks tracks, float frame) => tracks.Frames < 2 ? 0f : tracks.Duration * frame / (tracks.Frames - 1);

    private static void Apart(QsTransform[] a, QsTransform[] b, ref float turn, ref float move)
    {
        for (var i = 0; i < a.Length; i++)
        {
            turn = MathF.Max(turn, Angle(a[i].Rotation, b[i].Rotation));
            move = MathF.Max(move, MathF.Max((a[i].Translation - b[i].Translation).Length(), (a[i].Scale - b[i].Scale).Length()));
        }
    }

    private static float Angle(Quaternion a, Quaternion b)
    {
        if (Quaternion.Dot(a, b) < 0f)
            b = -b;
        return 4f * MathF.Asin(MathF.Min(1f, 0.5f * (a - b).Length())) * 180f / MathF.PI;
    }

    private static void Between(T t)
    {
        foreach (var (kind, clip) in new[] { ("predictive", Predictive(Made(40))), ("quantized", Quantized(Made(40))) })
        {
            var tracks = ClipTracks.Open(clip, null)!;
            QsTransform[] a = new QsTransform[Bones.Length], b = new QsTransform[Bones.Length], half = new QsTransform[Bones.Length], made = new QsTransform[Bones.Length];
            float turn = 0f, move = 0f;
            for (var f = 0; f < 39; f++)
            {
                tracks.Sample(TimeOf(tracks, f), default, a);
                tracks.Sample(TimeOf(tracks, f + 1), default, b);
                tracks.Sample(TimeOf(tracks, f + 0.5f), default, half);
                for (var i = 0; i < made.Length; i++)
                    made[i] = new QsTransform((a[i].Translation + b[i].Translation) / 2f, Quaternion.Lerp(a[i].Rotation, b[i].Rotation, 0.5f), (a[i].Scale + b[i].Scale) / 2f);
                Apart(made, half, ref turn, ref move);
            }

            t.Check($"{kind}: halfway two frames is halfway them, also over the edge of a block ({turn:F4} degrees, {move * 1000f:F4} mm)", turn < 0.05f && move < 0.0001f);

            tracks.Sample(-5f, default, a);
            tracks.Sample(0f, default, b);
            t.Check($"{kind}: before the beginning is the beginning", a.SequenceEqual(b));
            tracks.Sample(1000f, default, a);
            tracks.Sample(tracks.Duration, default, b);
            t.Check($"{kind}: after the end is the end", a.SequenceEqual(b));

            var mark = new QsTransform(new Vector4(9f), Quaternion.Identity, new Vector4(9f));
            Array.Fill(a, mark);
            tracks.Sample(0.3f, [false, true, false, false, true], a);
            tracks.Sample(0.3f, default, b);
            t.Check($"{kind}: only the tracks that are wanted are written", a[0] == mark && a[2] == mark && a[3] == mark && a[1] == b[1] && a[4] == b[4]);
        }
    }

    /// <summary> A number that goes from one end of its range to the other every frame: the foretold values run far out of the 14 bits, and come back. </summary>
    private static void Swinging(T t)
    {
        var made = Made(33);
        for (var f = 0; f < made.Length; f++)
            made[f][0] = made[f][0] with { Translation = new Vector4(f % 2 == 0 ? 1f : -1f, f % 3 - 1f, 0f, 0f) };
        var tracks = ClipTracks.Open(Predictive(made), null)!;
        tracks.Check();
        var into = new QsTransform[Bones.Length];
        float turn = 0f, move = 0f;
        for (var f = 0; f < made.Length; f++)
        {
            tracks.Sample(TimeOf(tracks, f), default, into);
            Apart(made[f], into, ref turn, ref move);
        }

        t.Check($"predictive: a number that swings from end to end comes back ({move * 1000f:F3} mm)", move < 0.0002f);
    }

    private static void AtRest(T t)
    {
        var rest = new QsTransform[BodyBones];
        for (var i = 0; i < rest.Length; i++)
            rest[i] = new QsTransform(new Vector4(i, 10f + i, 20f + i, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.1f * i), new Vector4(2f, 2f, 2f, 1f));
        var body = new ClipBody { Rest = rest };
        var clip = Quantized(Made(20), leaveOut: true);
        var tracks = new QuantizedTracks(clip, body);
        var into = new QsTransform[Bones.Length];
        tracks.Sample(0.2f, default, into);
        t.Check("quantized: what is left out is as the body rests", into[4].Translation == rest[7].Translation && into[4].Rotation == rest[7].Rotation && into[4].Scale == rest[7].Scale && tracks.AtRest == 7);
        t.Check("quantized: what is not left out is the clip's", MathF.Abs(into[1].Translation.Y - 0.2f) < 1e-4f && MathF.Abs(into[1].Scale.X - 1f) < 1e-4f);
        t.Check("quantized: a body without the bone that is left out is refused", Refuses(() => new QuantizedTracks(clip, new ClipBody { Rest = rest[..7] })));
        t.Check("quantized: a body without a bone that is all in the clip will do", !Refuses(() => new QuantizedTracks(Quantized(Made(20)), new ClipBody { Rest = rest[..2] })));
        new QuantizedTracks(clip, null).Check();
    }

    // ---- what does not add up ----

    private static bool Refuses(Action open)
    {
        try
        {
            open();
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    private static bool Refuses(Clip clip) => Refuses(() => ClipTracks.Open(clip, null)!.Check());

    /// <summary> The predictive format can tell that it is read rightly: a bit that is wrong makes a number not fill its bytes, or a block end elsewhere than the next begins. </summary>
    private static void Noticed(T t)
    {
        var clip = Predictive(Made(46));
        var data = (byte[])((HkArray)clip.Animation.Get("compressedData")!).Items;
        var ends = ClipFile.Ints(clip.Animation, "intData");
        var last = (int)ends[4];
        int noticed = 0, all = 0;
        for (var at = 0; at < last; at++)
            for (var bit = 0; bit < 8; bit += 3)
            {
                data[at] ^= (byte)(1 << bit);
                all++;
                if (Refuses(clip))
                    noticed++;
                data[at] ^= (byte)(1 << bit);
            }

        t.Check($"predictive: a wrong bit in any block but the last is noticed ({noticed} of {all})", noticed > 0.97 * all);
        t.Check("predictive: and without one the clip is fine again", !Refuses(clip));
    }

    private static void Refused(T t)
    {
        void Predict(string what, Action<HkObject> change)
        {
            var clip = Predictive(Made(40));
            change(clip.Animation);
            t.Check($"predictive: {what} is refused", Refuses(clip));
        }

        void Ints(HkObject o, string member, Action<long[]> change) => change((long[])((HkArray)o.Get(member)!).Items);

        Predict("one frame too many", o => o.Set("numFrames", 47L));
        Predict("no frame", o => o.Set("numFrames", 0L));
        Predict("fewer bones than tracks", o => o.Set("numBones", 4L));
        Predict("more bones than any body has", o => o.Set("numBones", 1L << 30));
        Predict("loose numbers", o => o.Set("numFloatSlots", 1L));
        Predict("a list of another length", o => Ints(o, "intArrayOffsets", i => i[5]--));
        Predict("lists that overlap", o => Ints(o, "intArrayOffsets", i => i[2] = i[4]));
        Predict("a list outside the file", o => Ints(o, "intArrayOffsets", i => i[8] = 1L << 40));
        Predict("a block outside the data", o => Ints(o, "intData", i => i[1] = 9));
        Predict("numbers in another order", o => Ints(o, "intData", i => (i[LayoutNumbers(o)], i[LayoutNumbers(o) + 1]) = (i[LayoutNumbers(o) + 1], i[LayoutNumbers(o)])));
        Predict("a step that is none", o => ((float[])((HkArray)o.Get("floatData")!).Items)[2] = float.NaN);
        Predict("data that ends early", o => o.Set("compressedData", new HkArray { Count = 100, Items = ((byte[])((HkArray)o.Get("compressedData")!).Items)[..100] }));
        Predict("no data", o => o.Set("compressedData", null));

        var bound = Predictive(Made(40));
        bound.Bones[2] = 4;
        t.Check("predictive: a track bound to a bone that does not move is refused", Refuses(bound));

        void Quant(string what, Action<byte[]> change)
        {
            var clip = Quantized(Made(40));
            change((byte[])((HkArray)clip.Animation.Get("data")!).Items);
            t.Check($"quantized: {what} is refused", Refuses(clip));
        }

        // The header's numbers by their place, two bytes each: all of them follow from each other.
        foreach (var at in new[] { 0, 2, 4, 6, 12, 14, 16, 18, 20, 22, 24, 26, 28, 30, 32, 34, 36, 38 })
            Quant($"another number at {at} of the header", d => d[at] ^= 0x10);
        Quant("another length", d => d[11] ^= 1);
        Quant("a bone that is not bound", d => d[40 + 4] = 0xFF);
        Quant("a number twice", d => d.AsSpan(U16(d, 32), 2).CopyTo(d.AsSpan(U16(d, 32) + 2)));
        Quant("a number that is no place, turn or size", d => d[U16(d, 32)] = 15);
        Quant("a step that is none", d => BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(U16(d, 38)), float.PositiveInfinity));
        Quant("a turn that leaves out a part that is not the largest", d => d.AsSpan(U16(d, 0) + 2 * U16(d, 20), 6).Fill(0x7F));

        var twice = Quantized(Made(40));
        twice.Bones[1] = 1;
        t.Check("quantized: two tracks on one bone are refused", Refuses(twice));
    }

    private static int LayoutNumbers(HkObject o) => (int)ClipFile.Ints(o, "intArrayOffsets")[4];

    private static int U16(byte[] d, int at) => BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(at));

    /// <summary> Files are anybody's: whatever is in them, only the one exception comes out. </summary>
    private static void Hostile(T t)
    {
        var random = new Random(5);
        int refused = 0, read = 0;
        string? other = null;
        long[] odd = [-1, 0, 1, 7, 255, 65535, 65536, int.MaxValue, int.MinValue, long.MaxValue, long.MinValue];
        for (var i = 0; i < 6000 && other == null; i++)
        {
            var clip = i % 2 == 0 ? Predictive(Made(1 + random.Next(40))) : Quantized(Made(1 + random.Next(40)), leaveOut: i % 4 == 1);
            for (var k = random.Next(1, 4); k > 0; k--)
            {
                var at = random.Next(clip.Animation.Values.Length);
                switch (clip.Animation.Values[at])
                {
                    case long:
                        clip.Animation.Values[at] = odd[random.Next(odd.Length)];
                        break;
                    case float:
                        clip.Animation.Values[at] = BitConverter.Int32BitsToSingle(random.Next(int.MinValue, int.MaxValue));
                        break;
                    case HkArray { Items: byte[] { Length: > 0 } bytes } array:
                        if (random.Next(4) == 0)
                            clip.Animation.Values[at] = new HkArray { Count = array.Count, Items = bytes[..random.Next(bytes.Length)] };
                        else
                            for (var n = random.Next(1, 6); n > 0; n--)
                                bytes[random.Next(random.Next(2) == 0 ? Math.Min(60, bytes.Length) : bytes.Length)] = (byte)random.Next(256);
                        break;
                    case HkArray { Items: long[] { Length: > 0 } ints } array:
                        if (random.Next(4) == 0)
                            clip.Animation.Values[at] = new HkArray { Count = array.Count, Items = ints[..random.Next(ints.Length)] };
                        else
                            ints[random.Next(ints.Length)] = random.Next(2) == 0 ? odd[random.Next(odd.Length)] : random.Next(70000);
                        break;
                    case HkArray { Items: float[] { Length: > 0 } floats }:
                        floats[random.Next(floats.Length)] = BitConverter.Int32BitsToSingle(random.Next(int.MinValue, int.MaxValue));
                        break;
                }
            }

            try
            {
                var tracks = ClipTracks.Open(clip, null)!;
                tracks.Check();
                var into = new QsTransform[tracks.Tracks];
                tracks.Sample(0.1f, default, into);
                tracks.Sample(tracks.Duration, default, into);
                read++;
            }
            catch (InvalidDataException)
            {
                refused++;
            }
            catch (Exception e)
            {
                other = $"{clip.Format}: {e.GetType().Name} {e.Message} {e.StackTrace}";
            }
        }

        t.Check($"clips with anything in them are read or refused, nothing else ({refused} refused, {read} read{(other == null ? "" : ", " + other)})", other == null && refused > 1000);
    }

    // ---- making the two formats ----

    private static Clip AsClip(ClipFormat format, string name, float duration, params (string Name, object? Value)[] values)
    {
        var type = new HkClass { Name = name };
        foreach (var (member, _) in values)
            type.Members.Add(new HkMember(member, HkTagfile.Int, 0, null));
        var animation = new HkObject(type);
        foreach (var (member, value) in values)
            animation.Set(member, value);
        return new Clip { Format = format, Duration = duration, Tracks = Bones.Length, Bones = [.. Bones], Animation = animation, File = new HkTagfile() };
    }

    private static HkArray Array_<TItem>(IEnumerable<TItem> items)
    {
        var all = items.ToArray();
        return new HkArray { Count = all.Length, Items = all };
    }

    private const int Top = 8191;

    private static Clip Predictive(QsTransform[][] made, bool fixedTurns = true)
    {
        int frames = made.Length, count = 9 * Bones.Length;
        var numbers = new float[frames, count];
        for (var f = 0; f < frames; f++)
            for (var i = 0; i < Bones.Length; i++)
            {
                var (move, turn, size) = (made[f][i].Translation, made[f][i].Rotation, made[f][i].Scale);
                if (turn.W < 0f)
                    turn = -turn;
                turn *= 1f / (MathF.Abs(turn.X) + MathF.Abs(turn.Y) + MathF.Abs(turn.Z) + turn.W);
                float[] nine = [move.X, move.Y, move.Z, turn.X, turn.Y, turn.Z, size.X, size.Y, size.Z];
                for (var k = 0; k < 9; k++)
                    numbers[f, 9 * i + k] = nine[k];
            }

        // Whole numbers of 14 bits, each number with its range, or -1 to 1 for the turns.
        List<float> steps = [], middles = [];
        var whole = new int[frames, count];
        var isFixed = new long[(count + 15) / 16];
        for (var n = 0; n < count; n++)
        {
            var column = Enumerable.Range(0, frames).Select(f => numbers[f, n]).ToArray();
            var (step, middle) = ((column.Max() - column.Min()) / (2 * Top), (column.Max() + column.Min()) / 2f);
            if (fixedTurns && n % 9 is >= 3 and < 6)
            {
                (step, middle) = (1f / Top, 0f);
                isFixed[n / 16] |= 1L << n % 16;
            }
            else
            {
                steps.Add(step);
                middles.Add(middle);
            }

            for (var f = 0; f < frames; f++)
                whole[f, n] = step > 0f ? Math.Clamp((int)MathF.Round((column[f] - middle) / step), -Top, Top) : 0;
        }

        var data = new List<byte>();
        var ends = new List<long>();
        for (var from = 0; from < frames; from += 15)
        {
            var here = Math.Min(16, frames - from);
            for (var group = 0; group < count; group += 16)
            {
                byte[] sizes = new byte[16];
                var body = new List<byte>();
                for (var n = 0; n < 16; n++)
                {
                    var jumps = new int[16];
                    int one = 0, two = 0, three = 0;
                    for (var f = 0; f < here && group + n < count; f++)
                    {
                        var value = whole[from + f, group + n];
                        jumps[f] = ((value - 3 * one + 3 * two - three + 8192) & 16383) - 8192;
                        (three, two, one) = (two, one, value);
                    }

                    var used = group + n < count ? here : 0;
                    var (early, late) = (Packed(jumps.AsSpan(0, 8), Math.Min(8, used)), Packed(jumps.AsSpan(8), Math.Max(0, used - 8)));
                    sizes[n] = (byte)(early.Length - 1 << 4 | late.Length - 1);
                    body.AddRange(early);
                    body.AddRange(late);
                }

                data.AddRange(sizes);
                data.AddRange(body);
            }

            ends.Add(data.Count & 0xFFFF);
            ends.Add(data.Count >> 16);
        }

        var moving = new long[(BodyBones + 15) / 16];
        foreach (var bone in Bones)
            moving[bone / 16] |= 1L << bone % 16;
        var places = Bones.SelectMany(b => new long[] { 0, 1, 2, 4, 5, 6, 8, 9, 10 }.Select(k => 12 * b + k)).ToArray();
        IEnumerable<long>[] lists = [ends, [], moving, isFixed, places, [], [], [], Bones.Select(b => (long)b).Concat(new long[8])];
        var offsets = new long[9];
        for (var i = 1; i < 9; i++)
            offsets[i] = offsets[i - 1] + lists[i - 1].Count();

        return AsClip(ClipFormat.Predictive, "hkaPredictiveCompressedAnimation", MathF.Max(1, frames - 1) / 30f, ("compressedData", Array_(data)), ("intData", Array_(lists.SelectMany(l => l))),
            ("intArrayOffsets", Array_(offsets)), ("floatData", Array_(steps.Concat(middles).Concat(new float[4]))), ("floatArrayOffsets", Array_(new long[] { 0, 0, steps.Count })),
            ("numBones", (long)BodyBones), ("numFloatSlots", 0L), ("numFrames", (long)frames));
    }

    /// <summary> Half a block of one number: from the low end up, a width of four bits and two values of that width, until all are there. </summary>
    private static byte[] Packed(ReadOnlySpan<int> jumps, int count)
    {
        var bits = UInt128.Zero;
        var at = 0;
        for (var i = 0; i < count; i += 2)
        {
            var width = Math.Max(Width(jumps[i]), Width(jumps[i + 1]));
            foreach (var (value, wide) in new[] { (width, 4), (jumps[i], width), (jumps[i + 1], width) })
            {
                bits |= (UInt128)(uint)(value & (1 << wide) - 1) << at;
                at += wide;
            }
        }

        var bytes = new byte[Math.Max(1, (at + 7) / 8)];
        for (var i = 0; i < bytes.Length; i++)
            bytes[^(i + 1)] = (byte)(bits >> 8 * i);
        return bytes;
    }

    private static int Width(int value)
    {
        if (value == 0)
            return 0;
        var width = 1;
        while (value < -(1 << width - 1) || value >= 1 << width - 1)
            width++;
        return width;
    }

    /// <param name="made"> The movement. </param>
    /// <param name="leaveOut"> Leaves the last track out altogether, as a bone that is as the body rests. </param>
    private static Clip Quantized(QsTransform[][] made, bool leaveOut = false)
    {
        var frames = made.Length;
        List<(int At, float Value)> stillNumbers = [];
        List<(int At, float Low, float Step, int Track, int Kind)> numbers = [];
        List<(int At, int Track)> stillTurns = [], turns = [];
        for (var i = 0; i < Bones.Length - (leaveOut ? 1 : 0); i++)
        {
            for (var k = 0; k < 6; k++)
            {
                var column = made.Select(m => Number(m[i], k)).ToArray();
                var at = 12 * Bones[i] + (k < 3 ? k : k + 5);
                if (column.Max() == column.Min())
                    stillNumbers.Add((at, column[0]));
                else
                    numbers.Add((at, column.Min(), (column.Max() - column.Min()) / 65535f, i, k));
            }

            (made.All(m => m[i].Rotation == made[0][i].Rotation) ? stillTurns : turns).Add((3 * Bones[i] + 1, i));
        }

        static int Round(int size, int to) => (size + to - 1) / to * to;
        var stillList = Round(40 + BodyBones, 2);
        var list = stillList + 2 * (stillNumbers.Count + stillTurns.Count);
        var stillValues = Round(list + 2 * (numbers.Count + turns.Count), 16);
        var low = Round(stillValues + 4 * stillNumbers.Count + 6 * stillTurns.Count, 16);
        var step = Round(low + 4 * numbers.Count, 16);
        var header = Round(step + 4 * numbers.Count, 16);
        var each = Round(2 * numbers.Count + 6 * turns.Count, 16);
        var data = new byte[Round(header + frames * each, 64)];
        var duration = MathF.Max(1, frames - 1) / 30f;
        void Put(int at, int value) => BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at), (ushort)value);
        void Real(int at, float value) => BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), value);

        Put(0, header);
        Put(2, BodyBones);
        Put(6, frames);
        Real(8, duration);
        Put(12, stillNumbers.Count);
        Put(14, stillTurns.Count);
        Put(20, numbers.Count);
        Put(22, turns.Count);
        foreach (var (value, i) in new[] { each, stillList, list, stillValues, low, step }.Select((v, i) => (v, i)))
            Put(28 + 2 * i, value);
        foreach (var bone in Bones)
            data[40 + bone] = 0xFF;
        foreach (var (at, i) in stillNumbers.Select(s => s.At).Concat(stillTurns.Select(s => s.At)).Select((v, i) => (v, i)))
            Put(stillList + 2 * i, at);
        foreach (var (at, i) in numbers.Select(s => s.At).Concat(turns.Select(s => s.At)).Select((v, i) => (v, i)))
            Put(list + 2 * i, at);
        for (var i = 0; i < stillNumbers.Count; i++)
            Real(stillValues + 4 * i, stillNumbers[i].Value);
        for (var i = 0; i < stillTurns.Count; i++)
            PutTurn(data.AsSpan(stillValues + 4 * stillNumbers.Count + 6 * i), made[0][stillTurns[i].Track].Rotation);
        for (var i = 0; i < numbers.Count; i++)
        {
            Real(low + 4 * i, numbers[i].Low);
            Real(step + 4 * i, numbers[i].Step);
        }

        for (var f = 0; f < frames; f++)
        {
            var at = header + f * each;
            for (var i = 0; i < numbers.Count; i++)
                Put(at + 2 * i, Math.Clamp((int)MathF.Round((Number(made[f][numbers[i].Track], numbers[i].Kind) - numbers[i].Low) / numbers[i].Step), 0, 65535));
            for (var i = 0; i < turns.Count; i++)
                PutTurn(data.AsSpan(at + 2 * numbers.Count + 6 * i), made[f][turns[i].Track].Rotation);
        }

        return AsClip(ClipFormat.Quantized, "hkaQuantizedAnimation", duration, ("data", Array_(data)), ("endian", 0L));
    }

    private static float Number(QsTransform t, int kind) => kind < 3 ? t.Translation[kind] : t.Scale[kind - 3];

    private static void PutTurn(Span<byte> into, Quaternion turn)
    {
        float[] parts = [turn.X, turn.Y, turn.Z, turn.W];
        var largest = Enumerable.Range(0, 4).MaxBy(i => MathF.Abs(parts[i]));
        var rest = Enumerable.Range(0, 4).Where(i => i != largest).Select(i => (int)MathF.Round(parts[i] / 0.000043161f) + 0x3FFF).ToArray();
        int[] top = [largest & 1, largest >> 1, parts[largest] < 0f ? 1 : 0];
        for (var i = 0; i < 3; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(into[(2 * i)..], (ushort)(rest[i] | top[i] << 15));
    }
}
